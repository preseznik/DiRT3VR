Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.Json
Imports System.Text.RegularExpressions
Imports Microsoft.Win32

Public Module SafeFiles
    Public ReadOnly JsonOptions As New JsonSerializerOptions With {.WriteIndented = True, .PropertyNameCaseInsensitive = True}

    Public Sub NoLinks(path As String)
        Dim current = IO.Path.GetFullPath(path)
        Do While Not String.IsNullOrEmpty(current)
            Try
                If (File.GetAttributes(current) And FileAttributes.ReparsePoint) <> 0 Then Throw New IOException("Linked paths are not supported: " & current)
            Catch ex As FileNotFoundException
                ' A new leaf is expected; its existing parents must still be checked.
            Catch ex As DirectoryNotFoundException
            End Try
            current = IO.Path.GetDirectoryName(current)
        Loop
    End Sub

    Public Function Hash(path As String) As String
        Using stream = File.OpenRead(path)
            Return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant()
        End Using
    End Function

    Public Function HashBytes(bytes As Byte()) As String
        Return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()
    End Function

    Public Function IsReadOnly(path As String) As Boolean
        Return (File.GetAttributes(path) And FileAttributes.ReadOnly) <> 0
    End Function

    Public Sub SetReadOnly(path As String, value As Boolean)
        Dim attributes = File.GetAttributes(path)
        Dim updated = If(value, attributes Or FileAttributes.ReadOnly, attributes And Not FileAttributes.ReadOnly)
        If updated <> attributes Then File.SetAttributes(path, updated)
    End Sub

    ' Attributes that SetFileAttributes accepts; the replacement keeps these from the file it replaces.
    Private Const CopiedAttributes As FileAttributes = FileAttributes.ReadOnly Or FileAttributes.Hidden Or FileAttributes.System Or FileAttributes.Archive Or FileAttributes.NotContentIndexed

    ' How long a change waits for a file another program has open.
    Private Const FileWaitMs As Integer = 1000

    ' Access denied, sharing violation and lock violation: what Windows reports when another program has the file open.
    Private Function InUse(ex As Exception) As Boolean
        Return (TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException) AndAlso {&H80070005, &H80070020, &H80070021}.Contains(ex.HResult)
    End Function

    Private Function Stamp(path As String) As (Exists As Boolean, Written As Date, Length As Long)
        Dim info As New FileInfo(path)
        Return (info.Exists, info.LastWriteTimeUtc, If(info.Exists, info.Length, 0L))
    End Function

    ' Whether a program has the file open for writing. Opening it without sharing writes fails while one does.
    Private Function BeingWritten(path As String) As Boolean
        Try
            Using New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)
                Return False
            End Using
        Catch ex As FileNotFoundException
            Return False
        Catch ex As Exception When InUse(ex)
            Return True
        End Try
    End Function

    ' Windows refuses to replace, delete or rename a file while another program has it open, and a virus scanner does
    ' that for a moment after a file is written (#eabcffd2). So wait briefly for path, but never change a file that
    ' changed meanwhile: callers checked its contents before. The comparison comes after any writer has closed the
    ' file, so it sees what was written. Giving up throws Windows' own error, which recovery acts on.
    Private Sub WhenFree(path As String, change As Action)
        Dim before = Stamp(path), started = Environment.TickCount64
        Do
            Dim failure As Runtime.ExceptionServices.ExceptionDispatchInfo
            Try
                change()
                Return
            Catch ex As Exception When InUse(ex)
                failure = Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex)
            End Try
            Do
                If Environment.TickCount64 - started >= FileWaitMs Then failure.Throw()
                Threading.Thread.Sleep(50)
            Loop While BeingWritten(path)
            If Not Stamp(path).Equals(before) Then failure.Throw()
        Loop
    End Sub

    ' File.Delete and File.Move that wait like that.
    Public Sub Delete(path As String)
        WhenFree(path, Sub() File.Delete(path))
    End Sub

    Public Sub Rename(path As String, destination As String)
        WhenFree(path, Sub() File.Move(path, destination))
    End Sub

    ' Replacing a file keeps its attributes. Players make game settings read-only on
    ' purpose, and Windows refuses to replace a read-only file even for administrators,
    ' so the flag is lifted only for the rename and is back afterwards (adapted from DiRT2VR).
    Public Sub WriteAtomic(path As String, bytes As Byte())
        NoLinks(path)
        Directory.CreateDirectory(IO.Path.GetDirectoryName(IO.Path.GetFullPath(path)))
        Dim temporary = path & "." & Guid.NewGuid().ToString("N") & ".tmp"
        Try
            Using stream As New FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None)
                stream.Write(bytes) : stream.Flush(True)
            End Using
            Dim existing = File.Exists(path)
            Dim wasReadOnly = existing AndAlso IsReadOnly(path)
            If existing Then
                Dim kept = File.GetAttributes(path) And CopiedAttributes
                File.SetAttributes(temporary, If(kept = 0, FileAttributes.Normal, kept))
            End If
            If wasReadOnly Then SetReadOnly(path, False)
            Try
                WhenFree(path, Sub() File.Move(temporary, path, True))
            Finally
                If wasReadOnly AndAlso File.Exists(path) Then SetReadOnly(path, True)
            End Try
        Finally
            If File.Exists(temporary) Then SetReadOnly(temporary, False) : File.Delete(temporary)
        End Try
    End Sub

    Public Sub SaveJson(Of T)(path As String, value As T)
        WriteAtomic(path, JsonSerializer.SerializeToUtf8Bytes(value, JsonOptions))
    End Sub

    Public Function ReadJson(Of T)(path As String) As T
        NoLinks(path)
        If New FileInfo(path).Length > 1024 * 1024 Then Throw New IOException("Data file is too large: " & path)
        Dim bytes = File.ReadAllBytes(path)
        ' Windows PowerShell 5.1 writes this prefix for -Encoding utf8.
        ' System.Text.Json's byte overload expects the JSON itself, without BOM.
        If bytes.Length >= 3 AndAlso bytes(0) = &HEF AndAlso bytes(1) = &HBB AndAlso bytes(2) = &HBF Then bytes = bytes.Skip(3).ToArray()
        Dim value = JsonSerializer.Deserialize(Of T)(bytes, JsonOptions)
        If value Is Nothing Then Throw New IOException("Empty data file: " & path)
        Return value
    End Function
End Module

Public Class InstallContext
    Public Const SupportedHash As String = "c502b495bb34a097440756769c80dcb36a79b618943f739e20d591d54171ff98"
    Public Const SimHubHash As String = "b2478172092f402b46b3246b1dd9108b1f8bdf999677f0c8ec39ae7c6ba5c6a7"
    Public Const SimHubDllHash As String = "43e2cf26a8983255c1220fb356a1fe2b4535faad3e8040ea402133e32244462e"
    Public Const SteamAppId As String = "321040"
    Public ReadOnly GameRoot As String
    Public ReadOnly UserRoot As String
    Public ReadOnly GraphicsPath As String
    Public ReadOnly PackageRoot As String
    Public ReadOnly Id As String

    Public Sub New(root As String, Optional userBase As String = Nothing, Optional graphics As String = Nothing, Optional package As String = Nothing)
        If String.IsNullOrWhiteSpace(root) OrElse Not Path.IsPathFullyQualified(root) Then Throw New ArgumentException("Select an absolute game folder.")
        If userBase IsNot Nothing AndAlso Not Path.IsPathFullyQualified(userBase) Then Throw New ArgumentException("The user data folder must be absolute.")
        If graphics IsNot Nothing AndAlso Not Path.IsPathFullyQualified(graphics) Then Throw New ArgumentException("The graphics file path must be absolute.")
        GameRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root))
        Id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(GameRoot.ToUpperInvariant()))).Substring(0, 24)
        UserRoot = Path.Combine(If(userBase, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DiRT3VR")), Id)
        GraphicsPath = If(graphics, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "My Games\DiRT3\hardwaresettings\hardware_settings_config.xml"))
        PackageRoot = Path.GetFullPath(If(package, AppContext.BaseDirectory))
    End Sub

    Public ReadOnly Property PreferencesPath As String
        Get
            Return Path.Combine(UserRoot, "settings.json")
        End Get
    End Property

    Public ReadOnly Property DiagnosticsPath As String
        Get
            Return Path.Combine(UserRoot, "diagnostics", "latest.json")
        End Get
    End Property

    Public Const UnsupportedGame As String = "This dirt3_game.exe is not supported: DiRT3VR needs the current Steam version of DiRT 3 Complete Edition (the 2019 update), with or without the verified SimHub telemetry fix. If you have it on Steam, open DiRT 3 Complete Edition → Properties → Installed Files → Verify integrity of game files, then try again. No game files were changed."

    Public Sub ValidateGame()
        SafeFiles.NoLinks(GameRoot)
        Dim executable = Path.Combine(GameRoot, "dirt3_game.exe")
        SafeFiles.NoLinks(executable)
        If Not File.Exists(executable) Then Throw New IOException("dirt3_game.exe was not found. Select the DiRT 3 Complete Edition game folder.")
        ' An older DiRT 3 build (the 2015 one, still version 1.2.0.0) has the same name but other code addresses, so the
        ' message says how to get the supported 2019 Steam build (iztok, 2026-11-04).
        Dim hash = SafeFiles.Hash(executable)
        If hash = SupportedHash Then Return
        If hash <> SimHubHash Then Throw New IOException(UnsupportedGame)
        ' SimHub changes only the verified Winsock import name; all native code stays identical.
        Dim shim = Path.Combine(GameRoot, "wsmock.dll")
        SafeFiles.NoLinks(shim)
        If Not File.Exists(shim) OrElse SafeFiles.Hash(shim) <> SimHubDllHash Then
            Throw New IOException("This game has the SimHub telemetry patch, but its matching wsmock.dll is missing or different. Reapply the official DiRT 3 telemetry fix from SimHub, then try again. No game files were changed.")
        End If
    End Sub

    ' The refusal names the processes it found (2026-11-06: a --launch restore refused once, about 9 s after the
    ' session's DiRT 3 was killed, and nothing showed which process it saw).
    Public Sub RequireClosed()
        Dim running = GameProcessIds.Invoke()
        If running.Length > 0 Then Throw New IOException("Close DiRT 3 before launching again or restoring files. Still running: " & String.Join(", ", running.Select(Function(id) "dirt3_game.exe (process " & id.ToString(Globalization.CultureInfo.InvariantCulture) & ")")) & ".")
    End Sub

    Public Shared Function GameRunning() As Boolean
        Return GameProcessIds.Invoke().Length > 0
    End Function

    ' The IDs of the running DiRT 3 processes; tests may replace it.
    Public Shared Property GameProcessIds As Func(Of Integer()) = AddressOf ListGameProcesses

    Private Shared Function ListGameProcesses() As Integer()
        Dim games = Process.GetProcessesByName("dirt3_game")
        Try
            Return games.Select(Function(game) game.Id).ToArray()
        Finally
            For Each game In games
                game.Dispose()
            Next
        End Try
    End Function

    ' How long the restore after a session waits for other DiRT 3 processes to close.
    Public Shared ReadOnly CloseGrace As TimeSpan = TimeSpan.FromSeconds(30)

    ' After the session's DiRT 3 has exited, before its files are restored: waits up to timeout for every DiRT 3
    ' process to be gone, so one still closing doesn't make the restore refuse. Returns whether none is left; if one
    ' is, the restore refuses as before and names it.
    Public Shared Async Function WaitUntilClosedAsync(timeout As TimeSpan, Optional interval As TimeSpan? = Nothing) As Task(Of Boolean)
        Dim waited = Stopwatch.StartNew()
        While GameRunning()
            If waited.Elapsed >= timeout Then Return False
            Await Task.Delay(If(interval, TimeSpan.FromMilliseconds(500)))
        End While
        Return True
    End Function
End Class

Public Class LauncherSettings
    Public Property Version As Integer = 1
    Public Property ModernInterface As Boolean = True
    Public Property RuntimeMode As String = "system" ' New installs and Restore launcher defaults follow the PC's active OpenXR runtime (#07626461, iztok); saved choices stay.
    Public Property SteamRuntimeManifest As String = ""
    Public Property VdxrRuntimeManifest As String = ""
    ' "Other OpenXR runtime" (#982a5c40): a 32-bit OpenXR runtime manifest the player browsed to, for headsets with
    ' their own runtime. Machine-specific like the other runtime paths; there is no discovery.
    Public Property OtherRuntimeManifest As String = ""
    Public Property DiagnosticLogging As Boolean = False
    ' On by default for new installs (#8ee44f40, iztok); a saved choice stays. Launch VR still needs a package with VR.
    Public Property ExperimentalVrEnabled As Boolean = True
    Public Property VrRenderScale As Integer = 100
    Public Property DesktopWidth As Integer = 0
    Public Property DesktopHeight As Integer = 0
    Public Property DesktopDisplayMode As String = "game"
    Public Property DesktopVSync As String = "game"
    Public Property SkipStartupMovies As Boolean = False
    Public Property RecenterKey As Integer = RecenterShortcut.DefaultKey
    Public Property RecenterModifiers As Integer = 0
    ' True: recentering turns to face forward and keeps the horizon level (default, as in GRID2VR).
    ' False: a manual recenter also resets pitch and roll.
    Public Property RecenterKeepLevel As Boolean = True
    ' Graphics quality per catalog field (GraphicsCatalog), applied at every launch; absent = Use game setting.
    Public Property GraphicsQuality As New Dictionary(Of String, String)
    ' VR-only quality per field, applied inside the VR session's temporary changes; absent = same as desktop.
    Public Property VrGraphicsQuality As New Dictionary(Of String, String)
    ' "normal" (DiRT 3's menus) or "direct" (direct practice: straight onto DirectRoute with DirectCar).
    Public Property LaunchMode As String = "normal"
    Public Property DirectRoute As Integer
    Public Property DirectCar As String = ""
    ' Laps for circuit routes (rallycross, Land Rush); point-to-point stages are one run.
    Public Property DirectLaps As Integer = 1
    ' AI opponents on circuits (0 = practice alone) and their cars: "class", "mixed" or "same" (DirectPractice).
    Public Property DirectOpponents As Integer
    Public Property DirectOpponentCars As String = "class"
    ' AI difficulty with opponents: -1 = DiRT 3's default (a direct start doesn't load the player's profile), 0 (easiest) to 5 (hardest).
    Public Property DirectDifficulty As Integer = -1
    ' After the finish: "quit" (DiRT 3 closes, as its benchmark start does) or "menus" (DiRT 3's main menu).
    Public Property DirectAfterFinish As String = "quit"
    ' Weather and time of day (#0e2b82ba): a track_model_conditions id of DirectRoute; 0, or a row of
    ' another route, is that route's default (DirectPractice.ChosenCondition).
    Public Property DirectConditions As Integer
    ' Direct practice assists and gearbox (a direct start doesn't load the player's profile, so these
    ' start from DiRT 3's defaults: ABS on, the others off, automatic gears).
    Public Property DirectGearbox As String = "automatic"
    Public Property DirectAbs As Boolean = True
    Public Property DirectStability As Boolean
    Public Property DirectCornerBraking As Boolean
    Public Property DirectThrottle As Boolean
    Public Property DirectSteering As Boolean
    ' VR seat positions per catalog car (SeatPositions), or one for every car; they belong to the
    ' player's body and rig, so settings profiles and Restore launcher defaults keep them.
    Public Property SeatOffsets As New Dictionary(Of String, SeatOffset)
    Public Property SeatSameForAll As Boolean
    Public Property SeatAllCars As New SeatOffset
    ' VR: start races in the cockpit view (the renderer's DIRT3VR_START_IN_COCKPIT; no camera file changes).
    Public Property StartInCockpit As Boolean
    ' VR cockpit comfort (#cd56379b): the session's cockpit view without DiRT 3's own G-force head movement,
    ' shake and distortion (on by default), and the driver or co-driver hidden. Kept with the seat settings.
    Public Property CockpitSteady As Boolean = True
    Public Property CockpitHideDriver As Boolean
    Public Property CockpitHideCoDriver As Boolean
    ' VR: how the cockpit steering wheel turns (CockpitWheels, #c4357d34), and the player's own wheel's rotation lock to
    ' lock for it. The player's rig, so settings profiles keep the local values; an invalid saved value falls back.
    Public Property CockpitWheel As String = CockpitWheels.Game
    Public Property CockpitWheelRotation As Integer = CockpitWheels.DefaultRotation
    ' Visual steering-wheel rumble only, in desktop and VR cockpit animation (#97f9c211).
    Public Property CockpitSteeringShakeOff As Boolean = True
    ' Controller rumble (#91571fbe, ported from GRID Autosport VR 0.2.16; RumbleLaunch, src/rumble.h): the strength of
    ' DiRT 3's own Xbox controller rumble, 100-400% in 10% steps (100 = the game's own), and engine and braking rumble
    ' the game doesn't have, 0-100% in 5% steps (0 = off). On by default; an invalid saved value falls back to its
    ' default. Machine and controller preferences, so settings profiles keep the local values.
    Public Const DefaultRumbleStrength As Integer = 300
    Public Const DefaultRumbleEngine As Integer = 40
    Public Const DefaultRumbleBraking As Integer = 60
    Public Property RumbleStrength As Integer = DefaultRumbleStrength
    Public Property RumbleEngine As Integer = DefaultRumbleEngine
    Public Property RumbleBraking As Integer = DefaultRumbleBraking
    ' The cockpit field of view on the monitor (#b330cc4f): degrees added to each car's own, 0 = DiRT 3's.
    ' Launch writes it into the cars' camera files for the session; VR uses the headset's own field of view.
    Public Property DesktopFov As Integer
    ' The VR HUD panel (#3652b9aa; Lens's renderer side): metres away, 1 to 5 in 0.1 m steps (it keeps its size
    ' in view), and whether it follows the view instead of staying where the view was last recentered.
    Public Const DefaultHudDistance As Decimal = 2D
    Public Property HudDistance As Decimal = DefaultHudDistance
    Public Property HudFollowView As Boolean
    ' The panel's size in percent and its place beside / above straight ahead in centimetres (#c22fe735, as in GRID
    ' Autosport VR); the in-game seat menu's HUD page sets them live, with the distance in 0.1 m steps.
    Public Const MinimumHudSize As Integer = 50, MaximumHudSize As Integer = 200, MaximumHudRight As Integer = 100, MinimumHudUp As Integer = -100, MaximumHudUp As Integer = 60
    Public Property HudSize As Integer = 100
    Public Property HudRight As Integer
    Public Property HudUp As Integer
    ' FPS and GPU usage in the headset (#4896ffd3; Lens's renderer side), and whether that display follows the view.
    Public Property PerfDisplay As Boolean
    Public Property PerfFollowView As Boolean
    ' Views on the flat screen in VR (#48208327; Lens's renderer side, iztok picked all three groups). Every 3D view
    ' is in stereo by default; a group turned on shows on the flat virtual screen instead, as Toggle VR does. The
    ' cockpit view always stays 3D.
    Public Property FlatCarViews As Boolean
    Public Property FlatCinematic As Boolean
    Public Property FlatMenus As Boolean

    ' DIRT3VR_FLAT_VIEWS (Lens's contract): the groups on the flat screen, comma-separated in the order car,
    ' cinematic, menus; "" when every view stays 3D.
    Public Function FlatViews() As String
        Dim groups As New List(Of String)
        If FlatCarViews Then groups.Add("car")
        If FlatCinematic Then groups.Add("cinematic")
        If FlatMenus Then groups.Add("menus")
        Return String.Join(",", groups)
    End Function
    ' Anisotropic filtering (#15714dd2; Wrench's renderer side): 0 = DiRT 3's own, 1 = off (trilinear), else 2/4/8/16×.
    ' DiRT 3 has no setting for it, so another choice goes to the renderer as DIRT3VR_ANISOTROPY; on the monitor
    ' that installs DiRT3VR's renderer for the Launch session.
    Public Shared ReadOnly AnisotropyLevels As Integer() = {0, 1, 2, 4, 8, 16}
    Public Property DesktopAnisotropy As Integer
    Public Property VrAnisotropy As Integer
    ' Bloom and light streaks + lens flares (#3c6d6ffa; Wrench's research, as DiRT2VR's bloom option): on (DiRT 3's
    ' own) by default, separately for the monitor and VR. Off edits DiRT 3's effect files for that session (PostEffects).
    Public Property DesktopBloom As Boolean = True
    Public Property VrBloom As Boolean = True
    Public Property DesktopGlare As Boolean = True
    Public Property VrGlare As Boolean = True
    ' Depth blur (#16c6c5f5): DiRT 3's depth of field, on by default as in DiRT 3. Its cinematic cameras (pre-race views,
    ' replays) blur everything beyond about 300 m; driving views have none.
    Public Property DesktopDepthBlur As Boolean = True
    Public Property VrDepthBlur As Boolean = True
    ' The colour filter (#24f76866; Wrench's research): DiRT 3's green/cyan tint from each track's colour palette. On
    ' (DiRT 3's own) by default; off gives every palette neutral colours, turns each track's tint off and its
    ' saturation to 1.0 for that session (ColourFilter, PostEffects.TintEdit and SaturationEdit).
    Public Property DesktopColourFilter As Boolean = True
    Public Property VrColourFilter As Boolean = True
    ' VR anti-aliasing (#c8076a1e): DiRT 3's own multisampling value for the VR session's graphics file. Lens's
    ' runs showed the eye copy works unchanged at 2xmsaa and 4xmsaa (the backbuffer stays single-sample);
    ' 8× isn't tested, so it isn't offered. Off by default, as every VR session ran before.
    Public Shared ReadOnly VrAntiAliasingChoices As String() = {"off", "2xmsaa", "4xmsaa"}
    Public Property VrAntiAliasing As String = "off"
    ' VR field of view (#16a86c75, as DiRT2VR's 70–100%) and helmet view (#47d16d40, GRID2VR issue #3; Lens's renderer
    ' side): the share of each eye's field of view kept, which crops the scene size the same way; helmet view
    ' crops only the top and bottom. Passed as DIRT3VR_VR_FOV_WIDTH / DIRT3VR_VR_FOV_HEIGHT when under 100.
    Public Const MinimumVrFieldOfView As Integer = 70
    ' Helmet view goes down to 50% (#47d16d40: a real helmet cuts the vertical view to 50-60%); the renderer accepts a
    ' height crop of 50-100% and a width crop of 70-100%.
    Public Const MinimumHelmetFieldOfView As Integer = 50
    Public Property VrFieldOfView As Integer = 100
    Public Property VrHelmetView As Boolean

    ' The lowest VR field of view: 50% with Helmet view (height only), 70% otherwise.
    Public Shared Function MinimumFieldOfView(helmetView As Boolean) As Integer
        Return If(helmetView, MinimumHelmetFieldOfView, MinimumVrFieldOfView)
    End Function

    ' VR hides the driver by the Seat option or for a cockpit wheel that turns all the way (CockpitWheels).
    Public Function HidesDriver() As Boolean
        Return CockpitHideDriver OrElse CockpitWheel = CockpitWheels.HideDriver
    End Function

    ' The kept width and height of each eye's field of view, in percent.
    Public Function VrFovWidth() As Integer
        Return If(VrHelmetView, 100, VrFieldOfView)
    End Function

    Public Function VrFovHeight() As Integer
        Return VrFieldOfView
    End Function
    ' Seat positions on the monitor too (Launch, #b330cc4f): the same camera files, journaled for a desktop session.
    Public Property SeatOnDesktop As Boolean
    ' The in-game seat menu's key (#bd820b32, docs/seat-channel.md): opens it, and saves and closes it; 0 = none.
    ' Tab by default, as in DiRT2VR (iztok: the same experience across the launchers), a key DiRT 3's own keyboard
    ' map leaves free. A saved key is kept. Kept with the other seat settings.
    Public Const DefaultSeatMenuKey As Integer = 9
    Public Property SeatMenuKey As Integer = DefaultSeatMenuKey
    Public Property SeatMenuModifiers As Integer
    ' A controller or wheel button that also opens the seat menu (#c137c681); machine-specific like RecenterDevice.
    Public Property SeatMenuButton As RecenterDeviceBinding
    ' The in-game seat menu on the monitor too (Launch; Lens's renderer side on #35826889): Launch then installs
    ' DiRT3VR's renderer for the session. Off by default; it needs a seat menu key or button.
    Public Property SeatMenuOnDesktop As Boolean
    ' Toggle VR (#288ceec1; Lens's renderer side): switches between stereo and a flat virtual screen while
    ' playing. F6 by default (DiRT2VR's F9 is DiRT 3's Replay UI On Off); 0 = no key. Kept with the seat menu key.
    Public Const DefaultToggleVrKey As Integer = 117
    Public Property ToggleVrKey As Integer = DefaultToggleVrKey
    Public Property ToggleVrModifiers As Integer
    ' An optional controller or wheel button for it; machine-specific like RecenterDevice.
    Public Property ToggleVrDevice As RecenterDeviceBinding
    ' Optional controller/wheel button; machine-specific, so never part of settings profiles.
    Public Property RecenterDevice As RecenterDeviceBinding

    ' Why a key can't open the seat menu, or "" when it can (0 = no key).
    Public Shared Function SeatMenuKeyProblem(key As Integer, modifiers As Integer, recenterKey As Integer, recenterModifiers As Integer) As String
        If key = 0 Then Return ""
        If Not RecenterShortcut.Valid(key, modifiers) OrElse (key >= 37 AndAlso key <= 40) OrElse key = 13 Then Return "Choose another seat menu key. The arrows and Enter move and save in the menu, and Windows shortcuts are reserved."
        If key = recenterKey AndAlso modifiers = recenterModifiers Then Return "The seat menu and recentering need different keys."
        Return ""
    End Function

    ' Why a key can't toggle VR, or "" when it can (0 = no key): never the recenter or seat menu key.
    Public Shared Function ToggleVrKeyProblem(key As Integer, modifiers As Integer, recenterKey As Integer, recenterModifiers As Integer, seatMenuKey As Integer, seatMenuModifiers As Integer) As String
        If key = 0 Then Return ""
        If Not RecenterShortcut.Valid(key, modifiers) Then Return "Choose another Toggle VR key. Windows shortcuts such as Alt+Tab are reserved."
        If key = recenterKey AndAlso modifiers = recenterModifiers Then Return "Toggle VR and recentering need different keys."
        If key = seatMenuKey AndAlso modifiers = seatMenuModifiers Then Return "Toggle VR and the seat menu need different keys."
        Return ""
    End Function

    Public Sub Validate()
        If Version <> 1 Then Throw New IOException("Unsupported launcher settings version. The existing settings were preserved.")
        If RuntimeMode = "openxr" Then RuntimeMode = "vdxr" ' Migrate the initial research build's system-runtime choice.
        If Not VrRuntime.Modes.Contains(RuntimeMode) Then Throw New IOException("Choose VDXR, SteamVR or another OpenXR runtime.")
        If OtherRuntimeManifest Is Nothing OrElse OtherRuntimeManifest.Length > 32768 Then Throw New IOException("Invalid OpenXR runtime path.")
        If SteamRuntimeManifest Is Nothing OrElse SteamRuntimeManifest.Length > 32768 Then Throw New IOException("Invalid SteamVR runtime path.")
        If VdxrRuntimeManifest Is Nothing OrElse VdxrRuntimeManifest.Length > 32768 Then Throw New IOException("Invalid VDXR runtime path.")
        If VrRenderScale < 50 OrElse VrRenderScale > 300 Then Throw New IOException("Choose a VR render scale between 50% and 300%.")
        If Not RecenterShortcut.Valid(RecenterKey, RecenterModifiers) Then Throw New IOException("Choose another recenter key. Windows shortcuts such as Alt+Tab are reserved.")
        Dim seatKey = SeatMenuKeyProblem(SeatMenuKey, SeatMenuModifiers, RecenterKey, RecenterModifiers)
        If seatKey <> "" Then Throw New IOException(seatKey)
        If SeatMenuKey = 0 Then SeatMenuModifiers = 0
        Dim toggleKey = ToggleVrKeyProblem(ToggleVrKey, ToggleVrModifiers, RecenterKey, RecenterModifiers, SeatMenuKey, SeatMenuModifiers)
        If toggleKey <> "" Then Throw New IOException(toggleKey)
        If ToggleVrKey = 0 Then ToggleVrModifiers = 0
        RecenterDevice?.Validate()
        If SeatMenuButton IsNot Nothing Then
            SeatMenuButton.Validate("seat menu")
            Dim reserved = SeatMenuInput.Reserved(SeatMenuButton)
            If reserved <> "" Then Throw New IOException(reserved)
            If SeatMenuButton.SameInput(RecenterDevice) Then Throw New IOException("The seat menu and recentering need different controller buttons.")
        End If
        If ToggleVrDevice IsNot Nothing Then
            ToggleVrDevice.Validate("Toggle VR")
            If ToggleVrDevice.SameInput(RecenterDevice) OrElse ToggleVrDevice.SameInput(SeatMenuButton) Then Throw New IOException("Toggle VR needs its own controller button, not the recenter or seat menu button.")
        End If
        DesktopGraphics.Validate(Me)
        GraphicsQuality = GraphicsCatalog.Current.Normalize(GraphicsQuality)
        VrGraphicsQuality = GraphicsCatalog.Current.Normalize(VrGraphicsQuality)
        If LaunchMode <> "normal" AndAlso LaunchMode <> "direct" Then Throw New IOException("Choose Normal launch or Direct practice.")
        If DirectRoute <> 0 AndAlso EventCatalog.Current.FindRoute(DirectRoute) Is Nothing Then Throw New IOException("Choose a listed route for direct practice.")
        If DirectCar Is Nothing OrElse (DirectCar <> "" AndAlso EventCatalog.Current.FindCar(DirectCar) Is Nothing) Then Throw New IOException("Choose a listed car for direct practice.")
        If LaunchMode = "direct" AndAlso (DirectRoute = 0 OrElse DirectCar = "") Then Throw New IOException("Choose a route and a car for direct practice.")
        If DirectLaps < 1 OrElse DirectLaps > 5 Then Throw New IOException("Choose 1 to 5 laps for direct practice.")
        If DirectOpponents < 0 OrElse DirectOpponents > DirectPractice.MaxOpponents Then Throw New IOException("Choose 0 to " & DirectPractice.MaxOpponents & " opponents for direct practice.")
        If Not DirectPractice.OpponentCarChoices.Contains(DirectOpponentCars) Then Throw New IOException("Choose which cars the opponents drive.")
        If DirectDifficulty < -1 OrElse DirectDifficulty > DirectPractice.MaxDifficulty Then Throw New IOException("Choose the AI difficulty for direct practice.")
        If Not DirectPractice.AfterFinishChoices.Contains(DirectAfterFinish) Then Throw New IOException("Choose what happens after the finish.")
        If DirectConditions < 0 Then Throw New IOException("Choose the conditions for direct practice.")
        If Not DirectPractice.GearboxChoices.Contains(DirectGearbox) Then Throw New IOException("Choose the gearbox for direct practice.")
        SeatAllCars = If(SeatAllCars, New SeatOffset) : SeatAllCars.ClearSessionFlags() : SeatAllCars.Validate()
        If HudDistance < 1D OrElse HudDistance > 5D OrElse HudDistance * 10D <> Decimal.Truncate(HudDistance * 10D) Then Throw New IOException("Choose a VR HUD distance from 1 to 5 m, in 0.1 m steps.")
        If HudSize < MinimumHudSize OrElse HudSize > MaximumHudSize OrElse HudSize Mod 5 <> 0 Then Throw New IOException("Choose a VR HUD size from 50% to 200%, in 5% steps.")
        If Math.Abs(HudRight) > MaximumHudRight OrElse HudUp < MinimumHudUp OrElse HudUp > MaximumHudUp Then Throw New IOException("Choose a VR HUD place within 100 cm sideways, 100 cm down and 60 cm up.")
        If VrFieldOfView < MinimumFieldOfView(VrHelmetView) OrElse VrFieldOfView > 100 Then
            Throw New IOException(If(VrHelmetView, "Choose a VR field of view from " & MinimumHelmetFieldOfView & "% to 100% for Helmet view.",
                                     "Choose a VR field of view from " & MinimumVrFieldOfView & "% to 100%, or tick Helmet view to go down to " & MinimumHelmetFieldOfView & "%."))
        End If
        If Not VrAntiAliasingChoices.Contains(VrAntiAliasing) Then Throw New IOException("Choose Off, 2× or 4× VR anti-aliasing.")
        If Not AnisotropyLevels.Contains(DesktopAnisotropy) OrElse Not AnisotropyLevels.Contains(VrAnisotropy) Then Throw New IOException("Choose Use game setting, Off, 2×, 4×, 8× or 16× anisotropic filtering.")
        If DesktopFov < -SeatOffset.FovNarrower OrElse DesktopFov > SeatOffset.FovWider Then Throw New IOException("Choose a cockpit field of view between " & SeatOffset.FovNarrower & "° narrower and " & SeatOffset.FovWider & "° wider.")
        If Not CockpitWheels.Modes.Contains(CockpitWheel) Then CockpitWheel = CockpitWheels.Game
        If Not CockpitWheels.ValidRotation(CockpitWheelRotation) Then CockpitWheelRotation = CockpitWheels.DefaultRotation
        If RumbleStrength < 100 OrElse RumbleStrength > 400 OrElse RumbleStrength Mod 10 <> 0 Then RumbleStrength = DefaultRumbleStrength
        If RumbleEngine < 0 OrElse RumbleEngine > 100 OrElse RumbleEngine Mod 5 <> 0 Then RumbleEngine = DefaultRumbleEngine
        If RumbleBraking < 0 OrElse RumbleBraking > 100 OrElse RumbleBraking Mod 5 <> 0 Then RumbleBraking = DefaultRumbleBraking
        Dim seats As New Dictionary(Of String, SeatOffset)(StringComparer.Ordinal)
        For Each pair In If(SeatOffsets, New Dictionary(Of String, SeatOffset)).OrderBy(Function(item) item.Key, StringComparer.Ordinal)
            If EventCatalog.Current.FindCar(pair.Key) Is Nothing Then Throw New IOException("Seat positions name an unknown car.")
            If pair.Value Is Nothing OrElse pair.Value.IsZero Then Continue For
            pair.Value.ClearSessionFlags()
            pair.Value.Validate()
            seats.Add(pair.Key, pair.Value)
        Next
        SeatOffsets = seats
    End Sub

    Public Shared Function Load(context As InstallContext) As LauncherSettings
        If Not File.Exists(context.PreferencesPath) Then Return New LauncherSettings With {.SteamRuntimeManifest = Discovery.SteamRuntime(), .VdxrRuntimeManifest = Discovery.VdxrRuntime()}
        Dim value = SafeFiles.ReadJson(Of LauncherSettings)(context.PreferencesPath)
        value.Validate()
        If String.IsNullOrWhiteSpace(value.VdxrRuntimeManifest) Then value.VdxrRuntimeManifest = Discovery.VdxrRuntime()
        Return value
    End Function

    Public Sub Save(context As InstallContext)
        Validate() : SafeFiles.SaveJson(context.PreferencesPath, Me)
    End Sub
End Class

Public Module Discovery
    Public Function VdxrRuntime() As String
        Return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Virtual Desktop Streamer\OpenXR\virtualdesktop-openxr-32.json")
    End Function

    Public Function SteamLibraries() As IEnumerable(Of String)
        Dim roots As New List(Of String)
        Try
            Using key = Registry.CurrentUser.OpenSubKey("Software\Valve\Steam")
                Dim path = TryCast(key?.GetValue("SteamPath"), String)
                If Not String.IsNullOrWhiteSpace(path) Then roots.Add(path.Replace("/", "\"))
            End Using
        Catch ex As Exception When TypeOf ex Is Security.SecurityException OrElse TypeOf ex Is UnauthorizedAccessException
            ' Discovery is optional; default install and manual selection remain available.
        End Try
        roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam"))
        For Each root In roots.ToArray()
            Dim libraries = Path.Combine(root, "steamapps", "libraryfolders.vdf")
            Try
                If File.Exists(libraries) Then
                    For Each match As Match In Regex.Matches(File.ReadAllText(libraries), """path""\s+""([^""]+)""")
                        roots.Add(match.Groups(1).Value.Replace("\\", "\"))
                    Next
                End If
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                ' A protected library listing must not prevent selecting a game manually.
            End Try
        Next
        Return roots.Distinct(StringComparer.OrdinalIgnoreCase)
    End Function

    ' Setup installs the launcher in a DiRT3VR subfolder of the game; a portable
    ' copy may also sit in the game folder itself.
    Public Function GameFolderNear(folder As String) As String
        Dim own = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder))
        For Each candidate In {own, Path.GetDirectoryName(own)}
            If candidate IsNot Nothing AndAlso File.Exists(Path.Combine(candidate, "dirt3_game.exe")) Then Return candidate
        Next
        Return Nothing
    End Function

    Public Function GamePath() As String
        Dim near = GameFolderNear(AppContext.BaseDirectory)
        If near IsNot Nothing Then Return near
        For Each root In SteamLibraries()
            Dim candidate = Path.Combine(root, "steamapps\common\DiRT 3 Complete Edition")
            If File.Exists(Path.Combine(candidate, "dirt3_game.exe")) Then Return candidate
        Next
        Return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam\steamapps\common\DiRT 3 Complete Edition")
    End Function

    Public Function SteamRuntime() As String
        For Each root In SteamLibraries()
            Dim candidate = Path.Combine(root, "steamapps\common\SteamVR\steamxr_win32.json")
            If File.Exists(candidate) Then Return candidate
        Next
        Return ""
    End Function
End Module
