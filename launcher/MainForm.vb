Imports System.Drawing
Imports System.Windows.Forms

Public Class MainForm
    Inherits LauncherForm
    Private Shared ReadOnly BuildVersion As String = GetType(MainForm).Assembly.GetName().Version.ToString(3)
    Private context As InstallContext
    Private settings As LauncherSettings
    Private savedSettings As String
    ' Direct practice's gearbox, chosen and saved in Driving controls (iztok, 2026-11-03).
    Private directGearbox As String = "automatic"
    Private profilePanel As SettingsProfilePanel
    Private busy As Boolean
    Private resourcesDisposed As Boolean
    Private windowReady As Boolean
    Private lastWindowState As FormWindowState = FormWindowState.Normal
    Private launchProgress As LaunchProgressMonitor
    Private interactive As InteractiveSession
    Private desktopStartup As DesktopStartupSession
    Private ReadOnly skipStartupMovies As New CheckBox With {.Name = "SkipStartupMovies", .Text = "Skip startup logo movies (experimental)", .AutoSize = True}
    Private ReadOnly recenterButton As New Button With {.Name = "RecenterKey", .AutoSize = True, .AccessibleName = "Recenter key"}
    Private ReadOnly updateNotice As New Button With {.Name = "UpdateAvailable", .AutoSize = True, .Visible = False, .Margin = New Padding(0, 4, 8, 0)}
    Private ReadOnly layerSummary As New Label With {.Name = "LayerSummary", .AutoSize = True, .UseMnemonic = False, .Margin = New Padding(0, 4, 0, 12)}
    Private availableUpdate As ReleaseUpdate
    Private ReadOnly recenterHint As New Label With {.Name = "RecenterHint", .AutoSize = True, .UseMnemonic = False, .Margin = New Padding(0, 4, 0, 12)}
    Private ReadOnly drivingSummary As New Label With {.Name = "DrivingSummary", .AutoSize = True, .UseMnemonic = False, .Margin = New Padding(0, 4, 0, 12)}
    Private recenterKey As Integer = RecenterShortcut.DefaultKey, recenterModifiers As Integer
    Private capturingRecenter As Boolean
    Private ReadOnly recenterDeviceButton As New Button With {.Name = "RecenterDevice", .AutoSize = True}
    Private ReadOnly clearRecenterDevice As New Button With {.Name = "ClearRecenterDevice", .Text = "Clear", .AutoSize = True}
    Private ReadOnly recenterKeepLevel As New CheckBox With {.Name = "RecenterKeepLevel", .Text = "Keep the horizon level when recentering", .AutoSize = True, .Checked = True}
    Private recenterDevice As RecenterDeviceBinding
    Private recenterWatcher As RecenterDeviceWatcher
    ' Toggle VR (#288ceec1): its key and controller button, and the button's watcher during VR.
    Private ReadOnly toggleKeyButton As New Button With {.Name = "ToggleVrKey", .AutoSize = True, .AccessibleName = "Toggle VR key"}
    Private ReadOnly noToggleKey As New Button With {.Name = "ClearToggleVrKey", .Text = "No key", .AutoSize = True}
    Private ReadOnly toggleDeviceButton As New Button With {.Name = "ToggleVrDevice", .AutoSize = True}
    Private ReadOnly clearToggleDevice As New Button With {.Name = "ClearToggleVrDevice", .Text = "Clear", .AutoSize = True}
    Private toggleKey As Integer = LauncherSettings.DefaultToggleVrKey, toggleModifiers As Integer
    Private capturingToggle As Boolean
    Private toggleDevice As RecenterDeviceBinding
    Private toggleWatcher As RecenterDeviceWatcher
    ' The in-game seat menu's key and controller button (#c137c681), and its controller reader during VR.
    Private ReadOnly seatMenuKeyButton As New Button With {.Name = "SeatMenuKey", .AutoSize = True, .AccessibleName = "Seat menu key"}
    Private ReadOnly noSeatMenuKey As New Button With {.Name = "ClearSeatMenuKey", .Text = "No key", .AutoSize = True}
    Private ReadOnly seatMenuDeviceButton As New Button With {.Name = "SeatMenuButton", .AutoSize = True}
    Private ReadOnly clearSeatMenuDevice As New Button With {.Name = "ClearSeatMenuButton", .Text = "Clear", .AutoSize = True}
    Private seatMenuKey As Integer = LauncherSettings.DefaultSeatMenuKey, seatMenuModifiers As Integer
    Private capturingSeatMenu As Boolean
    Private seatMenuDevice As RecenterDeviceBinding
    Private seatMenuReader As SeatMenuWatcher
    Private ReadOnly seatMenuDesktop As New CheckBox With {.Name = "SeatMenuOnDesktop", .Text = "Seat menu on the monitor too (Launch)", .AutoSize = True}
    Private ReadOnly cockpitSteeringShakeOff As New CheckBox With {.Name = "CockpitSteeringShakeOff", .Text = "Off (Experimental)", .AccessibleName = "Turn off cockpit steering-wheel shake (Experimental)", .AutoSize = True}
    Private ReadOnly cockpitGraphicsOptions As VerticalStack = Stack()
    Private ReadOnly experimental As New CheckBox With {.Name = "ExperimentalVR", .Text = "Enable experimental VR", .AutoSize = True}
    Private ReadOnly tabs As New ModernTabs With {.Name = "LauncherTabs", .Dock = DockStyle.Fill}
    ' Both can be selected and copied, for pasting into reports.
    Private ReadOnly state As New SelectableStatusText With {.Name = "SessionStatus", .AccessibleName = "Session status"}
    Private ReadOnly notice As New SelectableStatusText With {.Name = "Notice", .AccessibleName = "Launcher message", .Margin = New Padding(0, 12, 0, 8)}
    Private ReadOnly gameFolder As New TextBox With {.Name = "GameFolder", .ReadOnly = True}
    Private ReadOnly graphicsPath As New TextBox With {.Name = "GraphicsPath", .ReadOnly = True}
    Private ReadOnly runtime As New ComboBox With {.Name = "RuntimeChoice", .DropDownStyle = ComboBoxStyle.DropDownList}
    Private ReadOnly manifest As New TextBox With {.Name = "RuntimePath"}
    Private ReadOnly vdxrManifest As New TextBox With {.Name = "VdxrRuntimePath"}
    Private ReadOnly otherManifest As New TextBox With {.Name = "OtherRuntimePath"}
    Private ReadOnly modern As New AppearanceSwitch()
    Private ReadOnly logging As New CheckBox With {.Name = "DiagnosticLogging", .Text = "On", .AutoSize = True}
    Private ReadOnly renderScale As New ValueSlider("VrRenderScale", 50, 300, 100, "%", recommendedValue:=100)
    ' The VR HUD panel (#3652b9aa): 1 to 5 m in 0.1 m steps, its size and place (#c22fe735), and follow view.
    Private ReadOnly hudDistance As New ValueSlider("HudDistance", 10, 50, 20, " m", 10D, recommendedValue:=20)
    Private ReadOnly hudSize As New ValueSlider("HudSize", LauncherSettings.MinimumHudSize \ 5, LauncherSettings.MaximumHudSize \ 5, 20,
        valueLabels:=Enumerable.Range(LauncherSettings.MinimumHudSize \ 5, (LauncherSettings.MaximumHudSize - LauncherSettings.MinimumHudSize) \ 5 + 1).Select(Function(value) value * 5 & "%").ToArray(), recommendedValue:=20)
    Private ReadOnly hudUp As New ValueSlider("HudUp", LauncherSettings.MinimumHudUp, LauncherSettings.MaximumHudUp, 0, " cm", recommendedValue:=0)
    Private ReadOnly hudRight As New ValueSlider("HudRight", -LauncherSettings.MaximumHudRight, LauncherSettings.MaximumHudRight, 0, " cm", recommendedValue:=0)
    Private ReadOnly hudFollow As New CheckBox With {.Name = "HudFollowView", .Text = "Follow view", .AutoSize = True}
    ' FPS and GPU usage in the headset (#4896ffd3).
    Private ReadOnly perfDisplay As New CheckBox With {.Name = "PerfDisplay", .Text = "Show FPS and GPU usage in the headset", .AutoSize = True}
    Private ReadOnly perfFollow As New CheckBox With {.Name = "PerfFollowView", .Text = "Performance display follows view", .AutoSize = True, .Enabled = False}
    ' Views on the flat screen in VR (#48208327), off by default: every 3D view in stereo.
    Private ReadOnly flatCarViews As New CheckBox With {.Name = "FlatCarViews", .Text = "Car views outside the cockpit (chase, bonnet, bumper)", .AutoSize = True}
    Private ReadOnly flatCinematic As New CheckBox With {.Name = "FlatCinematic", .Text = "Cinematic cameras (race intros and replay cameras)", .AutoSize = True}
    Private ReadOnly flatMenus As New CheckBox With {.Name = "FlatMenus", .Text = "3D menu backgrounds", .AutoSize = True}
    Private ReadOnly desktopResolution As New ComboBox With {.Name = "DesktopResolution", .DropDownStyle = ComboBoxStyle.DropDownList}
    Private ReadOnly desktopMode As New ComboBox With {.Name = "DesktopDisplayMode", .DropDownStyle = ComboBoxStyle.DropDownList}
    Private ReadOnly desktopVSync As New ComboBox With {.Name = "DesktopVSync", .DropDownStyle = ComboBoxStyle.DropDownList}
    ' Anisotropic filtering (#15714dd2), LauncherSettings.AnisotropyLevels order.
    Private ReadOnly desktopAnisotropy As New ComboBox With {.Name = "DesktopAnisotropy", .DropDownStyle = ComboBoxStyle.DropDownList}
    Private ReadOnly vrAnisotropy As New ComboBox With {.Name = "VrAnisotropy", .DropDownStyle = ComboBoxStyle.DropDownList}
    ' Bloom and light streaks + lens flares (#3c6d6ffa), on by default, for the monitor and VR (as DiRT2VR's Bloom: On).
    Private ReadOnly desktopBloom As New CheckBox With {.Name = "DesktopBloom", .Text = "Off", .AccessibleName = "Desktop bloom off", .AutoSize = True}
    Private ReadOnly desktopGlare As New CheckBox With {.Name = "DesktopGlare", .Text = "Off", .AccessibleName = "Desktop light streaks and lens flares off", .AutoSize = True}
    Private ReadOnly vrBloom As New CheckBox With {.Name = "VrBloom", .Text = "Off", .AccessibleName = "VR bloom off", .AutoSize = True}
    Private ReadOnly vrGlare As New CheckBox With {.Name = "VrGlare", .Text = "Off", .AccessibleName = "VR light streaks and lens flares off", .AutoSize = True}
    ' The colour filter (#24f76866): DiRT 3's green/cyan track tint, on by default as in DiRT 3.
    Private ReadOnly desktopColourFilter As New CheckBox With {.Name = "DesktopColourFilter", .Text = "Off", .AccessibleName = "Desktop colour filter off", .AutoSize = True}
    Private ReadOnly vrColourFilter As New CheckBox With {.Name = "VrColourFilter", .Text = "Off", .AccessibleName = "VR colour filter off", .AutoSize = True}
    ' Depth blur (#16c6c5f5): DiRT 3's depth of field, on by default as in DiRT 3.
    Private ReadOnly desktopDepthBlur As New CheckBox With {.Name = "DesktopDepthBlur", .Text = "Off", .AccessibleName = "Desktop depth blur off", .AutoSize = True}
    Private ReadOnly vrDepthBlur As New CheckBox With {.Name = "VrDepthBlur", .Text = "Off", .AccessibleName = "VR depth blur off", .AutoSize = True}
    ' VR anti-aliasing (#c8076a1e), LauncherSettings.VrAntiAliasingChoices order.
    Private ReadOnly vrAntiAliasing As New ComboBox With {.Name = "VrAntiAliasing", .DropDownStyle = ComboBoxStyle.DropDownList}
    ' VR field of view and helmet view (#16a86c75, #47d16d40).
    Private ReadOnly vrFieldOfView As New ValueSlider("VrFieldOfView", LauncherSettings.MinimumVrFieldOfView, 100, 100, "%")
    ' Controller rumble (#91571fbe): 100-400% in 10% steps; engine and braking 0-100% in 5% steps, 0 shown as Off.
    Private ReadOnly rumbleStrength As New ValueSlider("RumbleStrength", 10, 40, LauncherSettings.DefaultRumbleStrength \ 10, valueLabels:=RumbleLabels(10, 40, 10, ""), recommendedValue:=LauncherSettings.DefaultRumbleStrength \ 10)
    Private ReadOnly rumbleEngine As New ValueSlider("RumbleEngine", 0, 20, LauncherSettings.DefaultRumbleEngine \ 5, valueLabels:=RumbleLabels(0, 20, 5, "Off"), recommendedValue:=LauncherSettings.DefaultRumbleEngine \ 5)
    Private ReadOnly rumbleBraking As New ValueSlider("RumbleBraking", 0, 20, LauncherSettings.DefaultRumbleBraking \ 5, valueLabels:=RumbleLabels(0, 20, 5, "Off"), recommendedValue:=LauncherSettings.DefaultRumbleBraking \ 5)
    Private ReadOnly vrHelmetView As New CheckBox With {.Name = "VrHelmetView", .Text = "Helmet view: crop only the top and bottom", .AutoSize = True, .Enabled = False}
    Private headsetResolution As HeadsetResolution
    Private ReadOnly resolutionSummary As New Label With {.Name = "VrResolutionSummary", .AutoSize = True}
    Private ReadOnly lastSessionSummary As New Label With {.Name = "LastVrSession", .AutoSize = True, .UseMnemonic = False, .Margin = New Padding(0, 4, 0, 12)}
    Private ReadOnly refreshHeadset As New Button With {.Name = "RefreshHeadset", .Text = "Refresh headset resolution", .AutoSize = True}
    Private directPicker As DirectPracticePicker
    ' How the cockpit steering wheel turns in VR (CockpitWheels order) and the player's own wheel's rotation for it.
    Private ReadOnly cockpitWheel As New ComboBox With {.Name = "CockpitWheel", .AccessibleName = "Cockpit steering wheel", .DropDownStyle = ComboBoxStyle.DropDownList}
    Private ReadOnly cockpitWheelRotation As New NumericUpDown With {.Name = "CockpitWheelRotation", .AccessibleName = "Your wheel's rotation in degrees", .Minimum = DrivingControls.MinimumWheelRotation, .Maximum = DrivingControls.MaximumWheelRotation, .Increment = 10, .Value = CockpitWheels.DefaultRotation, .Width = 92, .Anchor = AnchorStyles.Left}
    Friend Const CockpitWheelHelp As String = "DiRT 3 turns the steering wheel in the cockpit only as far as its driver's hands go, whatever your wheel's rotation. Hide driver hides the driver's body and arms and turns the cockpit wheel as far as your own. Follow keeps the driver: the wheel turns with yours, degree for degree, up to DiRT 3's full lock, and stays there as you turn further. For Launch VR only; handling and force feedback don't change."
    Friend Const CockpitWheelRotationHelp As String = "The rotation set in your wheel's own software (G HUB, Fanatec, Thrustmaster), lock to lock. If your steering in DiRT 3 reaches full lock earlier, for example with Wheel rotation… in Driving controls, DiRT3VR takes that into account."
    Private seatPicker As SeatPicker
    Private WithEvents desktopQuality As QualityChoices
    Private WithEvents vrQuality As QualityChoices
    Private ReadOnly potatoPreset As New Button With {.Name = "PotatoPreset", .Text = "Potato / Low-End", .AutoSize = True}
    Private ReadOnly vrBalancedPreset As New Button With {.Name = "VrBalancedPreset", .Text = "VR Balanced", .AutoSize = True}
    Private ReadOnly undoPreset As New Button With {.Name = "UndoGraphicsPreset", .Text = "Undo preset", .AutoSize = True, .Enabled = False}
    Private ReadOnly recommendButton As New Button With {.Name = "RecommendGraphics", .Text = "Recommend for this PC", .AutoSize = True}
    ' The controls before the last preset (desktop quality, VR quality, VR render scale), for Undo preset.
    Private presetUndo As (Desktop As Dictionary(Of String, String), Vr As Dictionary(Of String, String), Scale As Integer)?
    Private applyingPreset As Boolean
    Private ReadOnly graphicsDefaultsButton As New Button With {.Name = "GraphicsDefaults", .Text = "Restore graphics defaults…", .AutoSize = True}
    Private ReadOnly launcherDefaultsButton As New Button With {.Name = "LauncherDefaults", .Text = "Restore launcher defaults…", .AutoSize = True}
    Private ReadOnly probe As New Button With {.Name = "CheckRuntime", .Text = "Check runtime and headset", .AutoSize = True}
    Private ReadOnly probeStatus As New Label With {.Name = "ProbeStatus", .Text = "No runtime check has been performed in this session.", .AutoSize = True}
    Private ReadOnly diagnostics As New TextBox With {.Name = "Diagnostics", .ReadOnly = True, .Multiline = True, .ScrollBars = ScrollBars.Vertical, .Height = 230}
    Private ReadOnly desktop As New Button With {.Name = "LaunchDesktop", .Text = "Launch", .AutoSize = True}
    Private ReadOnly vr As New Button With {.Name = "LaunchVR", .Text = "Launch VR", .AutoSize = True, .Enabled = False}
    Private ReadOnly stopVrButton As New Button With {.Name = "StopVR", .Text = "Stop VR", .AutoSize = True, .Visible = False}
    Private ReadOnly save As New Button With {.Name = "SaveSettings", .Text = "Save settings", .AutoSize = True}
    Private ReadOnly recover As New Button With {.Name = "RestoreFiles", .Text = "Restore original files", .AutoSize = True}
    Private ReadOnly logs As New Button With {.Name = "OpenLogs", .Text = "Open logs", .AutoSize = True}
    Private ReadOnly tips As New ToolTip With {.AutoPopDelay = 20000}
    Private ReadOnly timer As New Timer With {.Interval = 1500}
    Private ReadOnly background As BackgroundHost
    Private ReadOnly launchTips As LaunchButtonTips
    Private ReadOnly exitTimer As New Timer With {.Interval = 6000}
    Private actionFailed As Boolean
    Private ReadOnly lifetime As New System.Threading.CancellationTokenSource()
    Private ReadOnly headers As New List(Of SectionHeader)
    Private collapsedSectionTitles As String

    Public Sub New(value As InstallContext)
        context = value
        Try
            settings = LauncherSettings.Load(context)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is System.Text.Json.JsonException
            settings = New LauncherSettings()
            notice.Text = "Stored preferences could not be loaded: " & ex.Message & " They remain unchanged until you save."
        End Try
        LauncherAppearance.Modern = settings.ModernInterface
        Text = "DiRT3VR " & BuildVersion & " — Research build"
        background = New BackgroundHost(Me, AddressOf ShowFromBackground, AddressOf StopVrKeepPlaying, AddressOf EndSession,
                                        Function() If(interactive Is Nothing, CType(Nothing, Boolean?), Not interactive.VrStopped))
        launchTips = New LaunchButtonTips(Me, tips)
        AddHandler exitTimer.Tick, Sub()
                                       exitTimer.Stop()
                                       If background.Active AndAlso Not SessionActive() Then Close()
                                   End Sub
        Font = New Font("Segoe UI", 10)
        AutoScaleMode = AutoScaleMode.Dpi
        MinimumSize = New Size(560, 540)
        ClientSize = New Size(900, 760)
        StartPosition = FormStartPosition.CenterScreen
        Dim layout As New TableLayoutPanel With {.Dock = DockStyle.Fill, .Padding = New Padding(20), .ColumnCount = 1, .RowCount = 5}
        layout.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        layout.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        layout.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        layout.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        layout.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        layout.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        Dim header As New TableLayoutPanel With {.Dock = DockStyle.Fill, .ColumnCount = 2, .AutoSize = True, .Margin = New Padding(0, 0, 0, 12)}
        header.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        header.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        header.Controls.Add(New Label With {.Text = "DiRT 3 VR", .Font = New Font(Font.FontFamily, 20, FontStyle.Bold), .AutoSize = True}, 0, 0)
        Dim help As New Button With {.Name = "HelpAbout", .Text = "?", .AccessibleName = "Help / About", .Size = New Size(36, 36)}
        AddHandler help.Click, Sub() ShowHelp()
        AddHandler updateNotice.Click, Sub() ShowHelp()
        Dim headerActions As New FlowLayoutPanel With {.AutoSize = True, .WrapContents = False, .Margin = New Padding(0), .Anchor = AnchorStyles.Top Or AnchorStyles.Right}
        headerActions.Controls.AddRange({updateNotice, viewPicker, help})
        header.Controls.Add(headerActions, 1, 0)
        layout.Controls.Add(header, 0, 0)
        state.Margin = New Padding(0, 0, 0, 12)
        layout.Controls.Add(state, 0, 1)
        layout.Controls.Add(tabs, 0, 2)
        BuildLauncher() : BuildGraphics() : BuildControls() : BuildSettings() : BuildAdvanced()
        headers.AddRange(FindHeaders(tabs))
        NewFeatures.Apply(layout)
        InitializeViews()
        For Each heading In headers
            AddHandler heading.CollapsedChanged, Sub() collapsedSectionTitles = WindowPreferences.JoinSections(headers.Where(Function(h) h.Collapsed).Select(Function(h) h.Title))
        Next
        ApplyCollapsedSections(WindowPreferences.Load(context).CollapsedSections)
        layout.Controls.Add(notice, 0, 3)
        layout.Controls.Add(New LauncherFooter(desktop, vr, save, recover, logs, stopVrButton), 0, 4)
        Controls.Add(layout)
        ApplySettings()
        RememberSavedSettings()
        AddHandler desktop.Click, Async Sub() Await ActionAsync(Async Function()
                                                                   If InstallContext.GameRunning() Then
                                                                       Dim window = GameWindow.Find(context)
                                                                       If window = IntPtr.Zero Then Throw New IOException("DiRT 3 is still loading or its game window is unavailable. Check the taskbar or Open logs.")
                                                                       GameWindow.Activate(window, explicitRequest:=True)
                                                                       Return
                                                                   End If
                                                                   Dim selected = CurrentSettings()
                                                                   Dim borderlessBounds = If(selected.DesktopDisplayMode = "borderless", DesktopDisplay.MainBounds(), Rectangle.Empty)
                                                                   Dim game As Process
                                                                   Try
                                                                       If DesktopStartupSession.NeedsSession(selected) Then
                                                                           desktopStartup = Await DesktopStartupSession.StartAsync(context, selected, borderlessBounds.Size)
                                                                           game = desktopStartup.Game
                                                                       Else
                                                                           game = Await Task.Run(Function() Session.LaunchDesktop(context, selected, borderlessBounds.Size))
                                                                       End If
                                                                   Catch ex As Exception
                                                                       Session.WriteLaunchStatus(context, "failed", ex.Message, 0, DateTime.UtcNow)
                                                                       Throw
                                                                   End Try
                                                                   Try
                                                                       If IsDisposed Then
                                                                           If desktopStartup Is Nothing Then game.Dispose()
                                                                           Return
                                                                       End If
                                                                       settings = selected
                                                                       RememberSavedSettings()
                                                                       launchProgress = New LaunchProgressMonitor(Me, game, context, borderlessBounds:=borderlessBounds, disposeProcess:=desktopStartup Is Nothing)
                                                                       AddHandler launchProgress.Completed, Sub(message As String)
                                                                                                                 launchProgress = Nothing
                                                                                                                 notice.Text = message
                                                                                                                 RefreshState()
                                                                                                             End Sub
                                                                       notice.Text = If(desktopStartup Is Nothing, "Starting DiRT 3… Closing this launcher leaves the game running.",
                                                                                        If(selected.LaunchMode = "direct", "Starting direct practice on the monitor… ", "Starting DiRT 3… ") & "DiRT3VR's temporary files are removed after exit, even if you close this window." &
                                                                                        If(desktopStartup.DrivingNote <> "", " " & desktopStartup.DrivingNote, "") &
                                                                                        If(desktopStartup.EffectsNote <> "", " " & desktopStartup.EffectsNote, "") &
                                                                                        If(desktopStartup.SeatsSkipped.Count > 0, " Cockpit changes (seat, comfort or field of view) not applied for " & String.Join(", ", desktopStartup.SeatsSkipped) & ": its camera file is missing or not in the expected format.", ""))
                                                                       launchProgress.Start()
                                                                       If desktopStartup?.SeatMenu IsNot Nothing Then StartSeatMenuReader(selected.SeatMenuButton)
                                                                   Finally
                                                                       If desktopStartup IsNot Nothing Then ObserveDesktopStartup()
                                                                   End Try
                                                               End Function)
        AddHandler save.Click, Sub() SafeAction(Sub()
                                                   CurrentSettings().Save(context)
                                                   RememberSavedSettings()
                                                   notice.Text = "Launcher settings saved. Settings profiles were not changed."
                                               End Sub)
        AddHandler vr.Click, Async Sub() Await ActionAsync(Async Function()
                                                              If interactive IsNot Nothing Then
                                                                  notice.Text = Await interactive.StopAsync()
                                                                  Return
                                                              End If
                                                              Dim selected = CurrentSettings()
                                                              interactive = Await InteractiveSession.StartAsync(context, selected, AddressOf ConfirmLayerBypass)
                                                              StartRecenterWatcher(selected.RecenterDevice)
                                                              StartToggleWatcher(selected.ToggleVrDevice)
                                                              StartSeatMenuReader(selected.SeatMenuButton)
                                                              UpdateLayerSummary()
                                                              settings = selected
                                                              RememberSavedSettings()
                                                              launchProgress = New LaunchProgressMonitor(Me, interactive.Game, context, vr:=True)
                                                              AddHandler launchProgress.Completed, Sub(message As String)
                                                                                                        launchProgress = Nothing
                                                                                                        notice.Text = message
                                                                                                        ' Once DiRT 3's window exists, say plainly if it loaded Windows' d3d11.dll instead of DiRT3VR's.
                                                                                                        Dim session = interactive
                                                                                                        If session IsNot Nothing AndAlso Not session.Game.HasExited Then
                                                                                                            Dim renderer = RendererLoad.Diagnose(context, session.Game.Id, session.LogDirectory)
                                                                                                            If renderer.Message IsNot Nothing Then notice.Text = renderer.Message
                                                                                                        End If
                                                                                                        RefreshState()
                                                                                                    End Sub
                                                              notice.Text = "Starting experimental VR. Original files are restored when DiRT 3 closes, even if you close this window." &
                                                                  If(interactive.SeatsSkipped.Count > 0, " Cockpit changes (seat, comfort or field of view) not applied for " & String.Join(", ", interactive.SeatsSkipped) & ": its camera file is missing or not in the expected format.", "") &
                                                                  If(interactive.MotionBlurNote <> "", " " & interactive.MotionBlurNote, "") &
                                                                  If(interactive.TheaterNote <> "", " " & interactive.TheaterNote, "") &
                                                                  If(interactive.ScaleNote <> "", " " & interactive.ScaleNote, "") &
                                                                  If(interactive.DrivingNote <> "", " " & interactive.DrivingNote, "")
                                                              launchProgress.Start()
                                                              ObserveInteractive()
                                                          End Function)
        AddHandler stopVrButton.Click, Sub() StopVrKeepPlaying()
        AddHandler recover.Click, Async Sub() Await ActionAsync(Async Function()
                                                                   Using lease = InteractiveSession.AcquireLease(context)
                                                                       notice.Text = Await RestoreOriginalFilesAsync()
                                                                   End Using
                                                               End Function)
        AddHandler logs.Click, Sub() SafeAction(Sub()
                                                   Directory.CreateDirectory(context.UserRoot)
                                                   Process.Start(New ProcessStartInfo(context.UserRoot) With {.UseShellExecute = True})?.Dispose()
                                               End Sub)
        AddHandler probe.Click, Async Sub() Await RefreshHeadsetAsync()
        AddHandler refreshHeadset.Click, Async Sub() Await RefreshHeadsetAsync()
        AddHandler renderScale.ValueChanged, Sub() UpdateResolutionLabels()
        For Each input As TextBox In {manifest, vdxrManifest, otherManifest, gameFolder}
            AddHandler input.TextChanged, Sub() InvalidateHeadset()
        Next
        AddHandler modern.CheckedChanged, Sub()
                                              LauncherAppearance.Modern = modern.Checked
                                              LauncherAppearance.Apply(Me)
                                          End Sub
        AddHandler runtime.SelectedIndexChanged, Sub()
                                                     manifest.Enabled = runtime.SelectedIndex = 1 AndAlso Not busy
                                                     vdxrManifest.Enabled = runtime.SelectedIndex = 0 AndAlso Not busy
                                                     otherManifest.Enabled = runtime.SelectedIndex = 2 AndAlso Not busy
                                                     InvalidateHeadset()
                                                     RefreshState()
                                                 End Sub
        AddHandler experimental.CheckedChanged, Sub() RefreshState()
        AddHandler timer.Tick, Sub()
                                   RefreshState()
                                   PollSeatMenu()
                               End Sub
        AddHandler SizeChanged, Sub()
                                   FitStatusText()
                                   RefreshLabelWidths(Me)
                               End Sub
        AddHandler Resize, Sub()
                               If windowReady AndAlso WindowState <> FormWindowState.Minimized Then lastWindowState = WindowState
                           End Sub
        AddHandler Shown, Sub() FitInitialWindow()
        AddHandler Shown, Async Sub() Await StartupUpdateCheckAsync()
        ' Old session logs, F8 captures and finished recovery records go after 30 days (newest 10 kept).
        AddHandler Shown, Async Sub() Await LogCleanup.RunAsync(context)
        tips.SetToolTip(graphicsDefaultsButton, "Set desktop display, VSync and quality options to Use game setting and VR render scale to 100%. Nothing is saved until Save settings or Launch.")
        tips.SetToolTip(launcherDefaultsButton, "Reset every launcher choice except VR runtime locations and the experimental VR opt-in. Nothing is saved until Save settings or Launch.")
        tips.SetToolTip(probe, "Check OpenXR and headset access without starting DiRT 3. This does not validate stereoscopic game rendering.")
        tips.SetToolTip(skipStartupMovies, "Skips the AMD and DiRT 3 logo movies in desktop and VR launches. Copyright and Press Start remain. The original startup file is restored when the game exits; closing this window keeps DiRT3VR running in the notification area until then.")
        UpdateResolutionLabels()
        RefreshState() : LoadDiagnostics()
        FitStatusText()
        timer.Start()
    End Sub

    Private Sub FitStatusText()
        Dim width = Math.Max(1, ClientSize.Width - 40)
        state.FitWidth(width) : notice.FitWidth(width)
    End Sub

    Private Function SectionTabs(title As String, topic As String) As ModernTabs
        Dim page As New TabPage(title) With {.Name = title, .Padding = New Padding(8), .UseVisualStyleBackColor = False}
        Dim sections As New ModernTabs With {.Name = title & "Sections", .AccessibleName = title & " sections", .Dock = DockStyle.Fill, .Multiline = True}
        Dim help = TopicLink(topic)
        help.Dock = DockStyle.Bottom
        page.Controls.Add(sections)
        page.Controls.Add(help)
        tabs.TabPages.Add(page)
        Return sections
    End Function

    Private Function SectionTab(sections As ModernTabs, title As String) As VerticalStack
        Dim tabPage As New TabPage(title) With {.Name = title, .Padding = New Padding(16), .AutoScroll = True, .UseVisualStyleBackColor = False}
        Dim content = Stack()
        tabPage.Controls.Add(content) : sections.TabPages.Add(tabPage)
        AddHandler tabPage.SizeChanged, Sub()
                                         content.Width = Math.Max(1, tabPage.ClientSize.Width - tabPage.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth)
                                         RefreshLabelWidths(content)
                                     End Sub
        Return Section(content, title)
    End Function

    Private Shared Iterator Function FindHeaders(parent As Control) As IEnumerable(Of SectionHeader)
        For Each child As Control In parent.Controls
            If TypeOf child Is SectionHeader Then Yield DirectCast(child, SectionHeader)
            For Each nested In FindHeaders(child)
                Yield nested
            Next
        Next
    End Function

    Public ReadOnly Property SectionHeaders As IReadOnlyList(Of SectionHeader)
        Get
            Return headers
        End Get
    End Property

    ' Collapsed section titles as saved with the window size; Nothing when all are open.
    Public ReadOnly Property CollapsedSections As String
        Get
            Return collapsedSectionTitles
        End Get
    End Property

    Public Sub ApplyCollapsedSections(saved As String)
        Dim titles = WindowPreferences.SplitSections(saved)
        For Each header In headers
            header.Collapsed = titles.Contains(header.Title)
        Next
    End Sub

    Private Sub FitInitialWindow()
        Dim work = Screen.FromControl(Me).WorkingArea
        Dim saved = WindowPreferences.Load(context)
        MinimumSize = New Size(Math.Min(Px(Me, 560), work.Width), Math.Min(Px(Me, 540), work.Height))
        Size = saved.Fit(work.Size, DeviceDpi, Size)
        ' Honor explicit placement (including offscreen test forms).
        If StartPosition <> FormStartPosition.Manual Then Location = New Point(work.Left + (work.Width - Width) \ 2, work.Top + (work.Height - Height) \ 2)
        windowReady = True
        If saved.Maximized Then WindowState = FormWindowState.Maximized
    End Sub

    Private Sub BuildLauncher()
        Dim sections = SectionTabs("Launcher", HelpStart)
        Dim launch = SectionTab(sections, "Launch mode")
        directPicker = New DirectPracticePicker(launch)
        launch.Controls.Add(Info("Direct practice starts DiRT 3 straight on the chosen route with your car, through DiRT 3's own benchmark start, without the menus. It works with Launch (on the monitor) and Launch VR; laps and up to 7 AI opponents apply to circuits, and after the finish DiRT 3 either closes by itself or returns to its menus, as you choose. Normal launch keeps DiRT 3's menus for careers, events and multiplayer."))
        launch.Controls.Add(TopicLink(HelpDirect))
        AddHandler directPicker.Changed, Sub() RefreshState()
        Dim startup = SectionTab(sections, "Startup")
        startup.Controls.Add(skipStartupMovies)
        startup.Controls.Add(Info("Applies to Launch and Launch VR. Copyright and Press Start remain. DiRT3VR restores the original startup file when the game closes, also when you close this window (it stays in the notification area until then). Leave this option off for multiplayer until compatibility is checked."))
        startup.Controls.Add(TopicLink(HelpStartup))
        Dim availability = SectionTab(sections, "VR availability")
        availability.Controls.Add(Info("Experimental VR works with VDXR, SteamVR or another OpenXR runtime when enabled in Advanced. All rendered 3D camera views use stereo and headset tracking, including cockpit, bonnet, bumper, chase and replay. Loading screens and movies use a virtual screen."))
        availability.Controls.Add(Info("Interactive play and camera transitions are still being validated. " & RuntimeCapabilities.SteamVrNote))
    End Sub

    Private Sub BuildGraphics()
        Dim sections = SectionTabs("Graphics", HelpGraphics)
        Dim desktopSettings = SectionTab(sections, "Desktop")
        desktopMode.Items.AddRange({"Use game setting", "Windowed", "Fullscreen", "Borderless"})
        desktopVSync.Items.AddRange({"Use game setting", "Off", "On"})
        Field(desktopSettings, "Display mode", desktopMode)
        Field(desktopSettings, "Resolution", desktopResolution)
        Field(desktopSettings, "VSync", desktopVSync)
        desktopAnisotropy.Items.AddRange(Anisotropy.Names) : vrAnisotropy.Items.AddRange(Anisotropy.Names)
        Field(desktopSettings, "Anisotropic filtering", desktopAnisotropy)
        For Each box In {desktopMode, desktopResolution, desktopVSync, desktopAnisotropy}
            StyleChoice(box, desktopSettings)
        Next
        AddHandler desktopMode.SelectedIndexChanged, Sub() desktopResolution.Enabled = desktopMode.SelectedIndex <> 3
        desktopSettings.Controls.Add(Info("Applies when you click Launch. Use game setting leaves that option unchanged. Desktop changes stay in the game's graphics file; a backup is saved before each change. Save settings only saves launcher preferences."))
        desktopSettings.Controls.Add(Info("Borderless fills the main display at its current resolution. Keep this launcher open until startup finishes. VR uses its own resolution, window mode and VSync settings."))
        desktopSettings.Controls.Add(Info("DiRT 3 has no anisotropic filtering option of its own. A choice other than Use game setting installs DiRT3VR's renderer for that Launch session, without VR, and removes it after DiRT 3 closes."))
        Field(desktopSettings, "Bloom", desktopBloom)
        Field(desktopSettings, "Light streaks and lens flares", desktopGlare)
        Field(desktopSettings, "Colour filter", desktopColourFilter)
        Field(desktopSettings, "Depth blur", desktopDepthBlur)
        desktopSettings.Controls.Add(Info("Tick Off to disable an effect; unchecked keeps it on, as in DiRT 3. Bloom is the glow around bright areas; light streaks and lens flares are the blue streak and the flares around the sun. The colour filter is the green or cyan tint DiRT 3 gives most tracks. Depth blur is the blur of everything beyond a few hundred metres in pre-race views and replays. Turned off, DiRT3VR edits DiRT 3's effect files for that session and puts them back after it closes."))
        Dim vrSettings = SectionTab(sections, "VR rendering")
        vrSettings.Controls.Add(Info(ExperimentalFiles.ProfileDescription))
        Field(vrSettings, "VR render scale", renderScale)
        Field(vrSettings, "Anisotropic filtering", vrAnisotropy)
        StyleChoice(vrAnisotropy, vrSettings)
        Field(vrSettings, "Bloom", vrBloom)
        Field(vrSettings, "Light streaks and lens flares", vrGlare)
        Field(vrSettings, "Colour filter", vrColourFilter)
        Field(vrSettings, "Depth blur", vrDepthBlur)
        vrSettings.Controls.Add(Info("Tick Off to disable an effect in VR. All four effects are on by default, with Off unchecked."))
        vrSettings.Controls.Add(cockpitGraphicsOptions)
        vrAntiAliasing.Items.AddRange({"Off", "2× MSAA", "4× MSAA"})
        Field(vrSettings, "Anti-aliasing", vrAntiAliasing)
        StyleChoice(vrAntiAliasing, vrSettings)
        Field(vrSettings, "Field of view", vrFieldOfView)
        vrSettings.Controls.Add(vrHelmetView)
        vrSettings.Controls.Add(Info("Below 100% the edges of each eye's view are cut off and that many fewer pixels are rendered, without stretching the picture, to save GPU time. Helmet view cuts only the top and bottom, like looking out of a helmet, and goes down to 50%; without it the field of view stops at 70%."))
        AddHandler vrFieldOfView.ValueChanged, Sub()
                                                   vrHelmetView.Enabled = vrFieldOfView.Value < 100
                                                   UpdateResolutionLabels()
                                               End Sub
        ' Helmet view goes down to 50% (#47d16d40); unticking it moves a lower value back up to 70%.
        AddHandler vrHelmetView.CheckedChanged, Sub()
                                                    vrFieldOfView.Minimum = LauncherSettings.MinimumFieldOfView(vrHelmetView.Checked)
                                                    UpdateResolutionLabels()
                                                End Sub
        vrSettings.Controls.Add(Info("Anti-aliasing smooths jagged edges in the headset. 2× costs about 7% of the frame rate and 4× about 12% (measured on an RTX 4080 SUPER); lower the render scale if the frame rate drops."))
        vrSettings.Controls.Add(Info("100% renders at the connected headset's recommended resolution per eye. Output stays at that recommendation; this slider changes scene detail. Applies on the next VR launch. Unsupported sizes are refused, and original game settings are restored afterward."))
        vrSettings.Controls.Add(resolutionSummary)
        vrSettings.Controls.Add(refreshHeadset)
        vrSettings.Controls.Add(lastSessionSummary)
        UpdateLastSession()
        vrSettings.Controls.Add(Info("Changing game graphics during VR can leave a recovery conflict; the launcher preserves your changes and the original backup."))
        Dim hud = SectionTab(sections, "VR HUD")
        Field(hud, "Distance", hudDistance)
        Field(hud, "Size", hudSize)
        Field(hud, "Height", hudUp)
        Field(hud, "Sideways", hudRight)
        hud.Controls.Add(hudFollow)
        hud.Controls.Add(Info("The HUD and the menus show on a transparent panel in front of you, 2 m away by default. Nearer or farther keeps the panel the same size in your view, so only how far away it seems changes. Size makes it larger or smaller; Height (+ up) and Sideways (+ right) move it from straight ahead. You can also place it while driving: open the seat menu, then press H, or Y on an Xbox controller. Follow view keeps it in front of you as you turn your head; off, it stays where you last recentered. Applies on the next VR launch."))
        hud.Controls.Add(perfDisplay)
        hud.Controls.Add(perfFollow)
        hud.Controls.Add(Info("A small display with frames per second and GPU usage, below straight ahead (or in front of you with follows view). Every VR session also measures its FPS for the Last VR session line under VR rendering, with or without the display."))
        AddHandler perfDisplay.CheckedChanged, Sub() perfFollow.Enabled = perfDisplay.Checked
        Dim flat = SectionTab(sections, "Flat screen in VR")
        flat.Controls.Add(Info("Every 3D view is in stereo. Tick a group to show it on the flat screen in front of you instead, as Toggle VR does; the cockpit view always stays 3D. Applies on the next VR launch."))
        flat.Controls.AddRange({flatCarViews, flatCinematic, flatMenus})
        BuildQuality(sections)
        sections.SelectedTab = sections.TabPages("VR rendering")
        AddHandler graphicsDefaultsButton.Click, Sub() RestoreDefaults(graphicsOnly:=True)
    End Sub

    ' Quality: DiRT 3's own presets and options from the embedded catalog, separately for desktop and VR.
    Private Sub BuildQuality(sections As ModernTabs)
        Dim quality = SectionTab(sections, "Quality")
        quality.Controls.Add(Info("Desktop: written into DiRT 3's graphics file at every launch (a backup is kept before it changes). Options on Use game setting stay as DiRT 3 has them; the others replace changes made in the game's own options menu on the next launch."))
        quality.Controls.Add(Info("VR: applied only while a VR session runs, together with DiRT3VR's other temporary changes, and undone when it ends. Options on Same as desktop use the desktop choice (or the game's setting)."))
        quality.Controls.Add(Info("These are DiRT 3's own presets and options (DirectX 11 values); Medium is the game's default."))
        Dim quick As New FlowLayoutPanel With {.Name = "GraphicsPresetActions", .AutoSize = True, .WrapContents = True, .Margin = New Padding(0, 0, 0, 8)}
        quick.Controls.AddRange({potatoPreset, vrBalancedPreset, recommendButton, undoPreset})
        quality.Controls.Add(quick)
        quality.Controls.Add(Info("Quick VR presets: Potato / Low-End sets VR quality to Ultra Low and VR render scale to 70%. VR Balanced keeps High's look with the crowd one step lower and leaves the render scale alone. Recommend for this PC tunes the VR render scale, or picks one of these presets, from your last VR session's measured frame rate when it ran the same VR quality. Undo preset brings back the controls from before the last preset until you change an option yourself."))
        Field(quality, "Game graphics file", graphicsPath)
        quality.Controls.Add(graphicsDefaultsButton)
        desktopQuality = New QualityChoices(SectionTab(sections, "Desktop quality"), "Quality", "Use game setting", "Use game settings")
        vrQuality = New QualityChoices(SectionTab(sections, "VR quality"), "VrQuality", "Same as desktop", "Same as desktop", {GraphicsCatalog.Current.VrBalanced()})
        AddHandler potatoPreset.Click, Sub() ApplyQuickPreset("potato")
        AddHandler recommendButton.Click, Sub() RecommendGraphics()
        AddHandler vrBalancedPreset.Click, Sub() ApplyQuickPreset("vrbalanced")
        AddHandler undoPreset.Click, Sub() UndoGraphicsPreset()
        AddHandler renderScale.ValueChanged, Sub() If Not applyingPreset Then ClearPresetUndo()
    End Sub

    Private Sub ClearPresetUndo()
        presetUndo = Nothing : undoPreset.Enabled = False
    End Sub

    Private Sub RememberForUndo()
        presetUndo = (desktopQuality.Values, vrQuality.Values, renderScale.Value) : undoPreset.Enabled = True
    End Sub

    Private Sub QualityPresetApplying() Handles desktopQuality.PresetApplying, vrQuality.PresetApplying
        If Not applyingPreset Then RememberForUndo()
    End Sub

    ' A manual change must never be thrown away by an older Undo copy.
    Private Sub QualityOptionEdited() Handles desktopQuality.OptionEdited, vrQuality.OptionEdited
        ClearPresetUndo()
    End Sub

    ' Potato / Low-End and VR Balanced (adapted from GRID2VR); only the VR controls change.
    Public Sub ApplyQuickPreset(id As String)
        RememberForUndo()
        applyingPreset = True
        Try
            If id = "potato" Then
                vrQuality.ChoosePreset("ultralow")
                renderScale.Value = 70
                notice.Text = "Potato / Low-End selected for VR: Ultra Low quality at 70% render scale. Save settings or Launch to keep it, or choose Undo preset."
            ElseIf id = "vrbalanced" Then
                vrQuality.ChoosePreset("vrbalanced")
                notice.Text = "VR Balanced selected: High quality with the crowd one step lower; render scale unchanged. Save settings or Launch to keep it, or choose Undo preset."
            Else
                Throw New ArgumentException("Unknown quick preset.")
            End If
        Finally
            applyingPreset = False
        End Try
        UpdateResolutionLabels()
    End Sub

    ' Recommend for this PC (#68e16dc9): applied to the controls with Undo; nothing is saved.
    Public Sub RecommendGraphics()
        Dim result As GraphicsRecommendation.Result
        Try
            result = GraphicsRecommendation.Recommend(LastVrSession.Load(context), CurrentSettings(), If(headsetResolution?.Width, 0), If(headsetResolution?.Height, 0))
        Catch ex As IOException
            notice.Text = "No recommendation: " & ex.Message
            Return
        End Try
        If result.Preset = GraphicsRecommendation.Unchanged Then
            notice.Text = result.Reason
            Return
        End If
        RememberForUndo()
        applyingPreset = True
        Try
            If result.Preset = GraphicsRecommendation.Potato Then
                vrQuality.ChoosePreset("ultralow")
            ElseIf result.Preset = GraphicsRecommendation.Balanced Then
                vrQuality.ChoosePreset("vrbalanced")
            End If
            renderScale.Value = Math.Clamp(result.Scale, 50, 300)
        Finally
            applyingPreset = False
        End Try
        UpdateResolutionLabels()
        notice.Text = result.Reason & " Save settings or Launch to keep it, or choose Undo preset."
    End Sub

    Public Sub UndoGraphicsPreset()
        If presetUndo Is Nothing Then Return
        Dim previous = presetUndo.Value
        applyingPreset = True
        Try
            desktopQuality.Values = previous.Desktop : vrQuality.Values = previous.Vr : renderScale.Value = previous.Scale
        Finally
            applyingPreset = False
        End Try
        ClearPresetUndo()
        UpdateResolutionLabels()
        notice.Text = "The graphics controls are back to how they were before the last preset."
    End Sub

    Private Sub InvalidateHeadset()
        headsetResolution = Nothing
        UpdateResolutionLabels()
    End Sub

    ' What the last VR session ran with: headset refresh rate and requested vs actual scene size.
    Private Sub UpdateLastSession()
        Dim last = LastVrSession.Load(context)
        lastSessionSummary.Text = If(last Is Nothing, "No VR session with rendering has been recorded yet. After one, its headset refresh rate, scene size and measured FPS appear here.", last.Describe())
    End Sub

    Private Sub UpdateResolutionLabels()
        resolutionSummary.Text = If(headsetResolution Is Nothing,
            "Connect your headset and refresh to see the recommended and rendered dimensions. The selected runtime is checked again before every VR launch.",
            headsetResolution.Summary(renderScale.Value, If(vrHelmetView.Checked, 100, vrFieldOfView.Value), vrFieldOfView.Value))
        RefreshLabelWidths(Me)
    End Sub

    Private Async Function RefreshHeadsetAsync() As Task
        Await ActionAsync(Async Function()
                              InvalidateHeadset()
                              resolutionSummary.Text = "Reading connected headset resolution…"
                              Try
                                  Dim current = CurrentSettings()
                                  Dim preflight = Await VrLayerPreflight.ReadHeadsetAsync(context, Function(layers) VrRuntime.ReadHeadsetAsync(context, current, lifetime.Token, layers:=layers), AddressOf ConfirmLayerBypass)
                                  headsetResolution = preflight.Headset
                                  If preflight.Warning <> "" Then notice.Text = preflight.Warning
                                  UpdateLayerSummary()
                                  UpdateResolutionLabels()
                                  probeStatus.Text = "Headset resolution detected. No game or VR session was started."
                                  LoadDiagnostics()
                              Catch
                                  resolutionSummary.Text = "Headset resolution unavailable. Connect through the selected runtime and refresh."
                                  Throw
                              End Try
                          End Function)
    End Function

    ' The driving bindings window (Controls → Driving controls, and the Simple view's shortcut).
    Private Sub OpenDrivingControls()
        Try
            Using dialog As New DrivingControlsForm(context)
                If dialog.ShowDialog(Me) = DialogResult.OK Then GearboxSaved(dialog.Gearbox)
            End Using
        Catch ex As IOException
            notice.Text = ex.Message
        End Try
        UpdateDrivingSummary()
    End Sub

    ' Driving controls saved the gearbox in the preferences: this window uses it and counts it as saved.
    Public Sub GearboxSaved(choice As String)
        directGearbox = choice
        If savedSettings Is Nothing Then Return
        Dim baseline = System.Text.Json.JsonSerializer.Deserialize(Of LauncherSettings)(savedSettings)
        baseline.DirectGearbox = choice
        savedSettings = System.Text.Json.JsonSerializer.Serialize(baseline)
    End Sub

    ' One line on the launcher's driving bindings, under Controls → Driving controls.
    Private Sub UpdateDrivingSummary()
        Try
            Dim saved = DrivingControls.Load(context)
            Dim devices = saved.Bindings.Select(Function(b) b.Device).Distinct(StringComparer.Ordinal).ToArray()
            drivingSummary.Text = If(Not saved.Enabled OrElse saved.Bindings.Count = 0, If(saved.UseProfile, "Off: direct practice uses the controls saved in your DiRT 3 profile.", "Off: direct practice uses DiRT 3's default preset for each device."),
                                     "On for direct practice" & If(saved.NormalLaunch, " and Normal launches", "") & ": " & saved.Bindings.Count.ToString(Globalization.CultureInfo.CurrentCulture) & If(saved.Bindings.Count = 1, " binding on ", " bindings on ") & String.Join(", ", devices) & ".")
        Catch ex As IOException
            drivingSummary.Text = "The driving controls file can't be read: " & ex.Message
        End Try
    End Sub

    Private Sub BuildControls()
        Dim sections = SectionTabs("Controls", HelpControls)
        Dim general = SectionTab(sections, "General")
        general.Controls.Add(Info("Use your existing keyboard, controller or wheel bindings in DiRT 3. During experimental VR, closing this window keeps DiRT3VR running in the notification area until the game exits and original files are restored."))
        Dim liveInput As New Button With {.Name = "LiveInput", .Text = "Live input and force feedback…", .AutoSize = True}
        general.Controls.Add(liveInput)
        general.Controls.Add(Info("Shows your wheel, pedals, shifter and controllers as Windows sees them, and tests rumble or force feedback. It doesn't change DiRT 3's controls."))
        Field(general, "Controller rumble", rumbleStrength)
        general.Controls.Add(Info(RumbleHelp))
        Field(general, "Engine", rumbleEngine)
        Field(general, "Braking", rumbleBraking)
        general.Controls.Add(Info(RumbleEffectsHelp))
        tips.SetToolTip(rumbleStrength, RumbleHelp)
        tips.SetToolTip(rumbleEngine, RumbleEffectsHelp)
        tips.SetToolTip(rumbleBraking, RumbleEffectsHelp)
        AddHandler liveInput.Click, Sub()
                                        Using monitor As New DrivingInputMonitor(DrivingInput.LibraryPath(context))
                                            monitor.ShowDialog(Me)
                                        End Using
                                    End Sub
        Dim driving = SectionTab(sections, "Driving controls")
        driving.Controls.Add(Info("Bind your wheel, pedals, shifter, controller and keys here for direct practice (Launch and Launch VR). A direct start doesn't load your DiRT 3 profile, so DiRT3VR reads the controls saved there (it never changes your save) and direct practice starts from those; with Direct practice starts from my DiRT 3 controls off, or without a saved profile, DiRT 3 uses its default preset for each device. Actions you don't bind here keep that binding. DiRT 3 saves control changes only when you leave its Controls menu and quit through its menus; ending the session or closing the window can lose them. With Also in Normal launches (on by default) DiRT 3 gets them in Normal launches too; off, Normal launches keep your profile's controls. A direct start drives with one device: the one bound to steering, or the one you pick under Drives with; without bindings here DiRT 3 picks the keyboard. Gearbox there sets automatic or manual gears for direct practice."))
        Dim drivingButton As New Button With {.Name = "DrivingControls", .Text = "Driving controls…", .AutoSize = True}
        driving.Controls.Add(drivingButton)
        driving.Controls.Add(drivingSummary)
        cockpitWheel.Items.AddRange(CockpitWheels.Names)
        Field(driving, "Cockpit steering wheel", cockpitWheel)
        StyleChoice(cockpitWheel, driving)
        driving.Controls.Add(Info(CockpitWheelHelp))
        Field(driving, "Your wheel's rotation (°)", cockpitWheelRotation)
        driving.Controls.Add(Info(CockpitWheelRotationHelp))
        tips.SetToolTip(cockpitWheel, CockpitWheelHelp)
        tips.SetToolTip(cockpitWheelRotation, CockpitWheelRotationHelp)
        AddHandler cockpitWheel.SelectedIndexChanged, Sub() cockpitWheelRotation.Enabled = cockpitWheel.SelectedIndex > 0
        AddHandler drivingButton.Click, Sub() OpenDrivingControls()
        UpdateDrivingSummary()
        Dim vrControls = SectionTab(sections, "VR and seat controls")
        Field(vrControls, "Recenter key", recenterButton)
        vrControls.Controls.Add(recenterHint)
        Dim deviceRow As New FlowLayoutPanel With {.AutoSize = True, .WrapContents = True, .Margin = New Padding(0)}
        deviceRow.Controls.AddRange({recenterDeviceButton, clearRecenterDevice})
        Field(vrControls, "Controller / wheel button", deviceRow)
        vrControls.Controls.Add(Info("Optional: a controller, wheel or button-box button (or D-pad / hat direction) that also recenters while DiRT 3 is in front. The launcher reads the device without taking it over and sends nothing to the game."))
        vrControls.Controls.Add(recenterKeepLevel)
        Dim toggleKeyRow As New FlowLayoutPanel With {.Name = "ToggleVrKeyRow", .AutoSize = True, .WrapContents = True, .Margin = New Padding(0)}
        toggleKeyRow.Controls.AddRange({toggleKeyButton, noToggleKey})
        Field(vrControls, "Toggle VR key", toggleKeyRow)
        Dim toggleDeviceRow As New FlowLayoutPanel With {.Name = "ToggleVrDeviceRow", .AutoSize = True, .WrapContents = True, .Margin = New Padding(0)}
        toggleDeviceRow.Controls.AddRange({toggleDeviceButton, clearToggleDevice})
        Field(vrControls, "Toggle VR button", toggleDeviceRow)
        vrControls.Controls.Add(Info("Switches the headset between VR and a flat screen in front of you while DiRT 3 is in front, for a view that looks wrong or uncomfortable; press again to go back. Every VR session starts in VR. F6 by default; the optional controller or wheel button works too. DiRT 3 also receives the key or button, so pick one the game doesn't use."))
        AddHandler toggleKeyButton.Click, Sub()
                                              capturingToggle = True
                                              UpdateToggleLabels()
                                              notice.Text = "Press the new Toggle VR key, with Ctrl, Alt or Shift if you like. Esc cancels."
                                          End Sub
        AddHandler toggleKeyButton.LostFocus, Sub()
                                                  If Not capturingToggle Then Return
                                                  capturingToggle = False : UpdateToggleLabels()
                                              End Sub
        AddHandler noToggleKey.Click, Sub() ClearToggleKey()
        AddHandler toggleDeviceButton.Click, Sub()
                                                 Using dialog As New RecenterDeviceForm(DrivingInput.LibraryPath(context), "Toggle VR button",
                                                                                        "Press the button, or the D-pad / hat direction, on your controller, wheel or button box that should switch between VR and a flat screen.")
                                                     If dialog.ShowDialog(Me) = DialogResult.OK AndAlso dialog.Binding IsNot Nothing Then SetToggleDevice(dialog.Binding)
                                                 End Using
                                             End Sub
        AddHandler clearToggleDevice.Click, Sub() SetToggleDevice(Nothing)
        tips.SetToolTip(toggleKeyButton, "Click, then press the key or key combination that switches between VR and a flat screen while DiRT 3 is in front.")
        UpdateToggleLabels()
        vrControls.Controls.Add(Info("On (recommended): recentering turns the view to face forward and keeps the horizon level, however your head is tilted. Off: the key or button also resets pitch and roll, so the way you hold your head when you press it becomes level; useful if your headset sits tilted. The automatic centering at the start of VR always keeps the horizon level."))
        AddHandler recenterDeviceButton.Click, Sub()
                                                   Using dialog As New RecenterDeviceForm(DrivingInput.LibraryPath(context))
                                                       If dialog.ShowDialog(Me) = DialogResult.OK AndAlso dialog.Binding IsNot Nothing Then SetRecenterDevice(dialog.Binding)
                                                   End Using
                                               End Sub
        AddHandler clearRecenterDevice.Click, Sub() SetRecenterDevice(Nothing)
        UpdateRecenterDeviceLabel()
        vrControls.Controls.Add(Info("Head tracking applies to every rendered 3D camera view, including replay."))
        AddHandler recenterButton.Click, Sub()
                                             capturingRecenter = True
                                             UpdateRecenterLabel()
                                             notice.Text = "Press the new recenter key, with Ctrl, Alt or Shift if you like. Esc cancels."
                                         End Sub
        AddHandler recenterButton.LostFocus, Sub()
                                                 If Not capturingRecenter Then Return
                                                 capturingRecenter = False : UpdateRecenterLabel()
                                             End Sub
        tips.SetToolTip(recenterButton, "Click, then press the key or key combination that recenters the headset view while DiRT 3 is in front.")
        UpdateRecenterLabel()
        Dim seat = SectionTab(sections, "Seat")
        seat.Controls.Add(Info("Moves your eye point in the cockpit, per car, for example to match the headset to your seat and rig: sideways (+ left), height and forward. Launch VR applies it, and Launch too when Also when playing on the monitor is on: DiRT3VR writes the car's camera file for the session and restores it after exit."))
        seatPicker = New SeatPicker(seat, steadyCameraParent:=cockpitGraphicsOptions)
        Field(cockpitGraphicsOptions, "Cockpit steering-wheel shake", cockpitSteeringShakeOff)
        tips.SetToolTip(cockpitSteeringShakeOff, "Removes DiRT 3's artificial steering-wheel twitch in desktop and VR cockpit animation. Checked by default. Keeps the original steering range, handling and force feedback. Unchecked keeps the game's animation. Save and relaunch to apply.")
        Dim menuKeyRow As New FlowLayoutPanel With {.Name = "SeatMenuKeyRow", .AutoSize = True, .WrapContents = True, .Margin = New Padding(0)}
        menuKeyRow.Controls.AddRange({seatMenuKeyButton, noSeatMenuKey})
        Field(seat, "Seat menu key", menuKeyRow)
        Dim menuDeviceRow As New FlowLayoutPanel With {.Name = "SeatMenuButtonRow", .AutoSize = True, .WrapContents = True, .Margin = New Padding(0)}
        menuDeviceRow.Controls.AddRange({seatMenuDeviceButton, clearSeatMenuDevice})
        Field(seat, "Seat menu button", menuDeviceRow)
        seat.Controls.Add(Info("During Launch VR this key, or the optional controller or wheel button, opens a seat menu in the headset; press it again to save and close. In the menu, the arrows, D-pad or hat move the seat, hold Shift or X to move sideways, Enter or A saves and Esc or B cancels. The race pauses while the menu is open, except online. What you save is kept here. DiRT 3 also receives the key or button that opens the menu, so pick one the game doesn't use."))
        seat.Controls.Add(seatMenuDesktop)
        seat.Controls.Add(Info("Off by default. With it on, Launch also installs DiRT3VR's renderer for the session (removed after exit) so the same menu opens over the game on the monitor; there PgUp / RB and PgDn / LB also make the cockpit field of view wider or narrower, saved as Cockpit field of view (monitor)."))
        AddHandler seatMenuKeyButton.Click, Sub()
                                                capturingSeatMenu = True
                                                UpdateSeatMenuLabels()
                                                notice.Text = "Press the new seat menu key, with Ctrl, Alt or Shift if you like. Esc cancels."
                                            End Sub
        AddHandler seatMenuKeyButton.LostFocus, Sub()
                                                    If Not capturingSeatMenu Then Return
                                                    capturingSeatMenu = False : UpdateSeatMenuLabels()
                                                End Sub
        AddHandler noSeatMenuKey.Click, Sub() ClearSeatMenuKey()
        AddHandler seatMenuDeviceButton.Click, Sub()
                                                   Using dialog As New RecenterDeviceForm(DrivingInput.LibraryPath(context), "Seat menu button",
                                                                                          "Press the button on your controller, wheel or button box that should open the in-game seat menu. On an Xbox controller the D-pad, A, B, X, LB and RB are the menu's own buttons.")
                                                       If dialog.ShowDialog(Me) = DialogResult.OK AndAlso dialog.Binding IsNot Nothing Then SetSeatMenuDevice(dialog.Binding)
                                                   End Using
                                               End Sub
        AddHandler clearSeatMenuDevice.Click, Sub() SetSeatMenuDevice(Nothing)
        tips.SetToolTip(seatMenuKeyButton, "Click, then press the key or key combination that opens the in-game seat menu while DiRT 3 is in front.")
        UpdateSeatMenuLabels()
        sections.SelectedTab = sections.TabPages("Driving controls")
    End Sub

    ' Public for the launcher tests: removes the Toggle VR key (the controller button, if any, still works).
    Public Sub ClearToggleKey()
        toggleKey = 0 : toggleModifiers = 0 : capturingToggle = False
        UpdateToggleLabels()
        notice.Text = If(toggleDevice Is Nothing, "Toggle VR key removed: nothing switches VR off during a session.", "Toggle VR key removed; the controller button still works.") & " Save settings or Launch to keep it."
    End Sub

    ' Public for the launcher tests; the dialog sets it after a button press.
    Public Sub SetToggleDevice(value As RecenterDeviceBinding)
        If value IsNot Nothing Then
            value.Validate("Toggle VR")
            Dim problem = If(value.SameInput(recenterDevice), value.Control() & " recenters the view.", If(value.SameInput(seatMenuDevice), value.Control() & " opens the seat menu.", ""))
            If problem <> "" Then
                notice.Text = problem & " Choose another button for Toggle VR."
                Return
            End If
        End If
        toggleDevice = value
        UpdateToggleLabels()
        notice.Text = If(value Is Nothing, "Toggle VR button cleared.", "Toggle VR button set to " & value.Describe() & ".") & " Save settings or Launch to keep it."
    End Sub

    Private Sub UpdateToggleLabels()
        toggleKeyButton.Text = If(capturingToggle, "Press a key…", If(toggleKey = 0, "None", RecenterShortcut.Describe(toggleKey, toggleModifiers)))
        noToggleKey.Enabled = toggleKey <> 0
        toggleDeviceButton.Text = If(toggleDevice Is Nothing, "Bind a button…", toggleDevice.Describe())
        clearToggleDevice.Enabled = toggleDevice IsNot Nothing
    End Sub

    ' Watches the bound Toggle VR button while this VR session runs, with the recenter button's handshake.
    Private Sub StartToggleWatcher(binding As RecenterDeviceBinding)
        toggleWatcher?.Dispose() : toggleWatcher = Nothing
        If binding Is Nothing OrElse interactive Is Nothing Then Return
        Try
            toggleWatcher = RecenterDeviceWatcher.ForSession(DrivingInput.LibraryPath(context), Handle, binding, interactive.Game.Id, interactive.ToggleRequestPath, "toggle-vr-controller.json")
            toggleWatcher.Start()
        Catch ex As IOException
            notice.Text &= " The Toggle VR button is unavailable: " & ex.Message
        End Try
    End Sub

    ' Public for the launcher tests: removes the seat menu key (the controller button, if any, still opens it).
    Public Sub ClearSeatMenuKey()
        seatMenuKey = 0 : seatMenuModifiers = 0 : capturingSeatMenu = False
        UpdateSeatMenuLabels()
        notice.Text = If(seatMenuDevice Is Nothing, "Seat menu key removed: the in-game seat menu is off.", "Seat menu key removed; the controller button still opens the menu.") & " Save settings or Launch to keep it."
    End Sub

    ' Public for the launcher tests; the dialog sets it after a button press.
    Public Sub SetSeatMenuDevice(value As RecenterDeviceBinding)
        If value IsNot Nothing Then
            value.Validate("seat menu")
            Dim problem = SeatMenuInput.Reserved(value)
            If problem = "" AndAlso value.SameInput(recenterDevice) Then problem = value.Control() & " recenters the view. Choose another button for the seat menu."
            If problem = "" AndAlso value.SameInput(toggleDevice) Then problem = value.Control() & " toggles VR. Choose another button for the seat menu."
            If problem <> "" Then
                notice.Text = problem
                Return
            End If
        End If
        seatMenuDevice = value
        UpdateSeatMenuLabels()
        notice.Text = If(value Is Nothing, "Seat menu button cleared.", "Seat menu button set to " & value.Describe() & ".") & " Save settings or Launch to keep it."
    End Sub

    Private Sub UpdateSeatMenuLabels()
        seatMenuKeyButton.Text = If(capturingSeatMenu, "Press a key…", If(seatMenuKey = 0, "None", RecenterShortcut.Describe(seatMenuKey, seatMenuModifiers)))
        noSeatMenuKey.Enabled = seatMenuKey <> 0
        seatMenuDeviceButton.Text = If(seatMenuDevice Is Nothing, "Bind a button…", seatMenuDevice.Describe())
        clearSeatMenuDevice.Enabled = seatMenuDevice IsNot Nothing
    End Sub

    ' Reads controllers for the in-game seat menu while this session runs (VR, or the monitor menu).
    Private Sub StartSeatMenuReader(button As RecenterDeviceBinding)
        seatMenuReader?.Dispose() : seatMenuReader = Nothing
        Dim channel = If(interactive?.SeatMenu, desktopStartup?.SeatMenu)
        If channel Is Nothing Then Return
        Try
            Dim gameId = If(interactive IsNot Nothing, interactive.Game.Id, desktopStartup.Game.Id)
            Dim logs = If(interactive IsNot Nothing, interactive.LogDirectory, desktopStartup.LogDirectory)
            seatMenuReader = New SeatMenuWatcher(DrivingInput.LibraryPath(context), Handle, channel, button, Function() RecenterDeviceWatcher.InFront(gameId), If(logs = "", Nothing, logs))
            seatMenuReader.Start()
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is DllNotFoundException OrElse TypeOf ex Is BadImageFormatException OrElse TypeOf ex Is EntryPointNotFoundException
            notice.Text &= " Controllers can't be used in the seat menu: " & ex.Message
        End Try
    End Sub

    ' Public for the launcher tests; the dialog sets it after a button press.
    Public Sub SetRecenterDevice(value As RecenterDeviceBinding)
        value?.Validate()
        If value IsNot Nothing AndAlso value.SameInput(seatMenuDevice) Then
            notice.Text = value.Control() & " opens the seat menu. Choose another button for recentering."
            Return
        End If
        If value IsNot Nothing AndAlso value.SameInput(toggleDevice) Then
            notice.Text = value.Control() & " toggles VR. Choose another button for recentering."
            Return
        End If
        recenterDevice = value
        UpdateRecenterDeviceLabel()
        notice.Text = If(value Is Nothing, "Controller / wheel recenter cleared.", "Recenter button set to " & value.Describe() & ".") & " Save settings or Launch to keep it."
    End Sub

    Private Sub UpdateRecenterDeviceLabel()
        recenterDeviceButton.Text = If(recenterDevice Is Nothing, "Bind a button…", recenterDevice.Describe())
        clearRecenterDevice.Enabled = recenterDevice IsNot Nothing
    End Sub

    ' Watches the bound controller/wheel button while this VR session runs.
    Private Sub StartRecenterWatcher(binding As RecenterDeviceBinding)
        recenterWatcher?.Dispose() : recenterWatcher = Nothing
        If binding Is Nothing OrElse interactive Is Nothing Then Return
        Try
            recenterWatcher = RecenterDeviceWatcher.ForSession(DrivingInput.LibraryPath(context), Handle, binding, interactive.Game.Id, interactive.RecenterRequestPath)
            recenterWatcher.Start()
        Catch ex As IOException
            notice.Text &= " Controller recenter is unavailable: " & ex.Message
        End Try
    End Sub

    Private Sub UpdateRecenterLabel()
        Dim keyText = RecenterShortcut.Describe(recenterKey, recenterModifiers)
        recenterButton.Text = If(capturingRecenter, "Press a key…", keyText)
        recenterHint.Text = "Press " & keyText & " while DiRT 3 is the foreground application to recenter the view. DiRT 3 also receives the key, so pick one the game doesn't use."
    End Sub

    Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
        If CaptureRecenterKey(keyData) OrElse CaptureSeatMenuKey(keyData) OrElse CaptureToggleKey(keyData) Then Return True
        Return MyBase.ProcessCmdKey(msg, keyData)
    End Function

    ' Handles one key press while the Toggle VR key button waits for a key (public for the launcher tests).
    Public Function CaptureToggleKey(keyData As Keys) As Boolean
        If Not capturingToggle Then Return False
        If RecenterShortcut.IsModifierOnly(keyData) Then Return True
        If keyData = Keys.Escape Then
            capturingToggle = False : UpdateToggleLabels()
            notice.Text = "Toggle VR key unchanged."
            Return True
        End If
        Dim key = CInt(keyData And Keys.KeyCode), modifiers = RecenterShortcut.Modifiers(keyData)
        Dim problem = LauncherSettings.ToggleVrKeyProblem(key, modifiers, recenterKey, recenterModifiers, seatMenuKey, seatMenuModifiers)
        If problem <> "" Then
            notice.Text = RecenterShortcut.Describe(key, modifiers) & " can't be used. " & problem & " Esc cancels."
            Return True
        End If
        toggleKey = key : toggleModifiers = modifiers : capturingToggle = False
        UpdateToggleLabels()
        notice.Text = "Toggle VR key set to " & RecenterShortcut.Describe(key, modifiers) & ". Save settings or Launch to keep it."
        Return True
    End Function

    ' Handles one key press while the seat menu key button waits for a key (public for the launcher tests).
    Public Function CaptureSeatMenuKey(keyData As Keys) As Boolean
        If Not capturingSeatMenu Then Return False
        If RecenterShortcut.IsModifierOnly(keyData) Then Return True
        If keyData = Keys.Escape Then
            capturingSeatMenu = False : UpdateSeatMenuLabels()
            notice.Text = "Seat menu key unchanged."
            Return True
        End If
        Dim key = CInt(keyData And Keys.KeyCode), modifiers = RecenterShortcut.Modifiers(keyData)
        Dim problem = LauncherSettings.SeatMenuKeyProblem(key, modifiers, recenterKey, recenterModifiers)
        If problem = "" AndAlso toggleKey <> 0 AndAlso key = toggleKey AndAlso modifiers = toggleModifiers Then problem = "Toggle VR and the seat menu need different keys."
        If problem <> "" Then
            notice.Text = RecenterShortcut.Describe(key, modifiers) & " can't be used. " & problem & " Esc cancels."
            Return True
        End If
        seatMenuKey = key : seatMenuModifiers = modifiers : capturingSeatMenu = False
        UpdateSeatMenuLabels()
        notice.Text = "Seat menu key set to " & RecenterShortcut.Describe(key, modifiers) & ". Save settings or Launch to keep it."
        Return True
    End Function

    ' Handles one key press while the recenter button waits for a key (public for the launcher tests).
    Public Function CaptureRecenterKey(keyData As Keys) As Boolean
        If Not capturingRecenter Then Return False
        If RecenterShortcut.IsModifierOnly(keyData) Then Return True
        If keyData = Keys.Escape Then
            capturingRecenter = False : UpdateRecenterLabel()
            notice.Text = "Recenter key unchanged."
            Return True
        End If
        Dim key = CInt(keyData And Keys.KeyCode), modifiers = RecenterShortcut.Modifiers(keyData)
        If Not RecenterShortcut.Valid(key, modifiers) Then
            notice.Text = RecenterShortcut.Describe(key, modifiers) & " can't be used. Choose another key; Windows shortcuts such as Alt+Tab are reserved. Esc cancels."
            Return True
        End If
        If seatMenuKey <> 0 AndAlso key = seatMenuKey AndAlso modifiers = seatMenuModifiers Then
            notice.Text = RecenterShortcut.Describe(key, modifiers) & " opens the seat menu. Choose another recenter key. Esc cancels."
            Return True
        End If
        If toggleKey <> 0 AndAlso key = toggleKey AndAlso modifiers = toggleModifiers Then
            notice.Text = RecenterShortcut.Describe(key, modifiers) & " toggles VR. Choose another recenter key. Esc cancels."
            Return True
        End If
        recenterKey = key : recenterModifiers = modifiers : capturingRecenter = False
        UpdateRecenterLabel()
        notice.Text = "Recenter key set to " & RecenterShortcut.Describe(key, modifiers) & ". Save settings or Launch to keep it."
        Return True
    End Function

    Private Sub BuildSettings()
        Dim sections = SectionTabs("Settings", HelpSettings)
        Dim appearance = SectionTab(sections, "Appearance")
        Field(appearance, "Modern interface", modern)
        Dim defaultsSection = SectionTab(sections, "Defaults")
        defaultsSection.Controls.Add(Info("Resets every launcher choice on all tabs: appearance, VR runtime, logging, startup, graphics, recenter key and controller button. VR runtime locations, the experimental VR opt-in and seat positions are kept. Game files, settings profiles and saves are not changed, and nothing is saved until Save settings or Launch."))
        defaultsSection.Controls.Add(launcherDefaultsButton)
        AddHandler launcherDefaultsButton.Click, Sub() RestoreDefaults(graphicsOnly:=False)
        Dim profiles = SectionTab(sections, "Settings profiles")
        profilePanel = New SettingsProfilePanel(context, AddressOf CurrentSettings,
            Function(profile) LoadSettingsProfile(profile, AddressOf ConfirmReplaceSettings))
        profiles.Controls.Add(profilePanel)
        Dim locations = SectionTab(sections, "Locations")
        Field(locations, "Game folder", gameFolder)
        Dim browse As New Button With {.Name = "BrowseGame", .Text = "Choose game folder…", .AutoSize = True}
        locations.Controls.Add(browse)
        AddHandler browse.Click, Sub() SafeAction(Sub()
                                                    If interactive IsNot Nothing OrElse desktopStartup IsNot Nothing OrElse InstallContext.GameRunning() Then Throw New IOException("Close DiRT 3 before changing installations.")
                                                    Using picker As New FolderBrowserDialog With {.Description = "Select DiRT 3 Complete Edition", .SelectedPath = context.GameRoot, .UseDescriptionForTitle = True}
                                                        If picker.ShowDialog(Me) <> DialogResult.OK Then Return
                                                        Dim chosen As New InstallContext(picker.SelectedPath, package:=context.PackageRoot)
                                                        chosen.ValidateGame()
                                                        Dim loaded = LauncherSettings.Load(chosen)
                                                        If HasUnsavedSettings() AndAlso Not ConfirmReplaceSettings() Then Return
                                                        context = chosen : settings = loaded : ApplySettings() : LoadDiagnostics()
                                                        RememberSavedSettings() : profilePanel.SetContext(context)
                                                        notice.Text = "Selected game folder. Settings are separate for each installation."
                                                    End Using
                                                End Sub)
        Dim runtimes = SectionTab(sections, "VR runtime")
        runtime.Items.AddRange({"VDXR", "SteamVR", VrRuntime.OtherName, VrRuntime.SystemName})
        StyleChoice(runtime, Me)
        Field(runtimes, "Runtime", runtime)
        Field(runtimes, "VDXR x86 manifest", vdxrManifest)
        Field(runtimes, "SteamVR x86 manifest", manifest)
        Field(runtimes, "Other OpenXR x86 manifest", otherManifest)
        Dim browseRuntime As New Button With {.Name = "BrowseRuntime", .Text = "Browse selected runtime…", .AutoSize = True}
        runtimes.Controls.Add(browseRuntime)
        ' The system default has no file to choose.
        AddHandler runtime.SelectedIndexChanged, Sub() browseRuntime.Enabled = runtime.SelectedIndex <> 3
        AddHandler browseRuntime.Click, Sub()
                                            Dim filename = If(runtime.SelectedIndex = 1, "steamxr_win32.json", If(runtime.SelectedIndex = 2, "*.json", "virtualdesktop-openxr-32.json"))
                                            Using picker As New OpenFileDialog With {.Filter = If(runtime.SelectedIndex = 2, "OpenXR runtime manifest|*.json", "32-bit runtime|" & filename), .FileName = If(runtime.SelectedIndex = 2, "", filename)}
                                                If picker.ShowDialog(Me) = DialogResult.OK Then
                                                    Select Case runtime.SelectedIndex
                                                        Case 1 : manifest.Text = picker.FileName
                                                        Case 2 : otherManifest.Text = picker.FileName
                                                        Case Else : vdxrManifest.Text = picker.FileName
                                                    End Select
                                                End If
                                            End Using
                                        End Sub
        runtimes.Controls.Add(Info("For VDXR, connect through Virtual Desktop; for SteamVR, start SteamVR with your headset connected. OpenXR (system default) uses whichever 32-bit OpenXR runtime your PC has set active, as DiRT2VR does: Virtual Desktop, SteamVR or your headset's own software. The selected runtime is used only by the launched process; DiRT3VR never changes your system OpenXR default."))
        runtimes.Controls.Add(Info("Other OpenXR runtime: for a headset with its own OpenXR runtime, browse to that runtime's .json file. DiRT 3 is a 32-bit game, so the runtime must include a 32-bit part; Check runtime and headset tells whether it works. Only VDXR and SteamVR have been tried with DiRT3VR so far."))
        runtimes.Controls.Add(probe) : runtimes.Controls.Add(probeStatus)
        Dim addOns As New Button With {.Name = "VrCompatibility", .Text = "OpenXR add-ons…", .AutoSize = True}
        runtimes.Controls.Add(addOns) : runtimes.Controls.Add(layerSummary)
        AddHandler addOns.Click, Sub()
                                     Using dialog As New VrCompatibilityForm(context)
                                         dialog.ShowDialog(Me)
                                     End Using
                                     UpdateLayerSummary()
                                 End Sub
        UpdateLayerSummary()
        runtimes.Controls.Add(TopicLink(HelpRuntime))
        Dim options = SectionTab(sections, "Diagnostics")
        options.Controls.Add(Info("Startup results and failures are always recorded in Open logs."))
        Field(options, "Diagnostic logging", logging)
        options.Controls.Add(Info("Adds a presentation trace to the next VR session's log: movie shaders, final composites and draws outside the eye passes, for up to 180 seconds or 512 records. It records metadata only, with no GPU readback. Leave it off unless you are asked for diagnostics."))
        options.Controls.Add(TopicLink(HelpFiles))
        sections.SelectedTab = sections.TabPages("VR runtime")
    End Sub

    Private Sub BuildAdvanced()
        Dim sections = SectionTabs("Advanced", HelpVr)
        Dim capability = SectionTab(sections, "Implementation status")
        capability.Controls.Add(experimental)
        capability.Controls.Add(Info("On by default: Launch VR starts the experimental VR session, with VDXR, SteamVR or another OpenXR runtime chosen under Settings → VR runtime. Untick it to use DiRT3VR on the monitor only. Full camera, effects and sustained-driving validation is still in progress. A runtime check alone does not establish game support."))
        capability.Controls.Add(Info("Stop VR turns the headset off and keeps DiRT 3 running on the monitor. End session, or quitting in the game, closes DiRT 3; original files are restored after it closes. You can close this window meanwhile: DiRT3VR stays in the notification area and quits once the files are back."))
        capability.Controls.Add(TopicLink(HelpSession))
        capability.Controls.Add(Info("Supported executable SHA-256: " & InstallContext.SupportedHash))
        Dim status = SectionTab(sections, "Latest diagnostic report")
        status.Controls.Add(diagnostics)
        Dim refresh As New Button With {.Name = "RefreshDiagnostics", .Text = "Refresh report", .AutoSize = True}
        status.Controls.Add(refresh)
        AddHandler refresh.Click, Sub() LoadDiagnostics()
    End Sub

    Private Sub ApplySettings()
        gameFolder.Text = context.GameRoot : graphicsPath.Text = context.GraphicsPath
        modern.Checked = settings.ModernInterface
        runtime.SelectedIndex = Math.Max(0, Array.IndexOf(VrRuntime.Modes, settings.RuntimeMode))
        manifest.Text = settings.SteamRuntimeManifest : manifest.Enabled = runtime.SelectedIndex = 1
        vdxrManifest.Text = If(String.IsNullOrWhiteSpace(settings.VdxrRuntimeManifest), Discovery.VdxrRuntime(), settings.VdxrRuntimeManifest)
        vdxrManifest.Enabled = runtime.SelectedIndex = 0
        otherManifest.Text = settings.OtherRuntimeManifest : otherManifest.Enabled = runtime.SelectedIndex = 2
        logging.Checked = settings.DiagnosticLogging
        experimental.Checked = settings.ExperimentalVrEnabled
        skipStartupMovies.Checked = settings.SkipStartupMovies
        recenterKey = settings.RecenterKey : recenterModifiers = settings.RecenterModifiers : capturingRecenter = False : UpdateRecenterLabel()
        recenterDevice = settings.RecenterDevice : UpdateRecenterDeviceLabel()
        seatMenuKey = settings.SeatMenuKey : seatMenuModifiers = settings.SeatMenuModifiers : seatMenuDevice = settings.SeatMenuButton : capturingSeatMenu = False : UpdateSeatMenuLabels()
        toggleKey = settings.ToggleVrKey : toggleModifiers = settings.ToggleVrModifiers : toggleDevice = settings.ToggleVrDevice : capturingToggle = False : UpdateToggleLabels()
        seatMenuDesktop.Checked = settings.SeatMenuOnDesktop
        cockpitSteeringShakeOff.Checked = settings.CockpitSteeringShakeOff
        cockpitWheel.SelectedIndex = Math.Max(0, Array.IndexOf(CockpitWheels.Modes, settings.CockpitWheel))
        cockpitWheelRotation.Value = settings.CockpitWheelRotation : cockpitWheelRotation.Enabled = cockpitWheel.SelectedIndex > 0
        rumbleStrength.Value = settings.RumbleStrength \ 10 : rumbleEngine.Value = settings.RumbleEngine \ 5 : rumbleBraking.Value = settings.RumbleBraking \ 5
        recenterKeepLevel.Checked = settings.RecenterKeepLevel
        renderScale.Value = settings.VrRenderScale
        ShowHudPlacement() : hudFollow.Checked = settings.HudFollowView
        perfDisplay.Checked = settings.PerfDisplay : perfFollow.Checked = settings.PerfFollowView : perfFollow.Enabled = perfDisplay.Checked
        flatCarViews.Checked = settings.FlatCarViews : flatCinematic.Checked = settings.FlatCinematic : flatMenus.Checked = settings.FlatMenus
        applyingPreset = True
        desktopQuality.Values = settings.GraphicsQuality : vrQuality.Values = settings.VrGraphicsQuality
        seatPicker.Apply(settings.SeatOffsets, settings.SeatSameForAll, settings.SeatAllCars, settings.DirectCar, settings.StartInCockpit, settings.SeatOnDesktop)
        seatPicker.ApplyComfort(settings.CockpitSteady, settings.CockpitHideDriver, settings.CockpitHideCoDriver)
        seatPicker.ApplyFieldOfView(settings.DesktopFov)
        directGearbox = settings.DirectGearbox
        directPicker.ApplyAssists(settings.DirectAbs, settings.DirectStability, settings.DirectCornerBraking, settings.DirectThrottle, settings.DirectSteering)
        directPicker.Apply(settings.LaunchMode, settings.DirectRoute, settings.DirectCar, settings.DirectLaps, settings.DirectOpponents, settings.DirectOpponentCars, settings.DirectDifficulty, settings.DirectAfterFinish, settings.DirectConditions)
        applyingPreset = False
        ClearPresetUndo()
        desktopMode.SelectedIndex = Array.IndexOf({"game", "windowed", "fullscreen", "borderless"}, settings.DesktopDisplayMode)
        desktopVSync.SelectedIndex = Array.IndexOf({"game", "off", "on"}, settings.DesktopVSync)
        desktopAnisotropy.SelectedIndex = Math.Max(0, Array.IndexOf(LauncherSettings.AnisotropyLevels, settings.DesktopAnisotropy))
        vrAnisotropy.SelectedIndex = Math.Max(0, Array.IndexOf(LauncherSettings.AnisotropyLevels, settings.VrAnisotropy))
        desktopBloom.Checked = Not settings.DesktopBloom : desktopGlare.Checked = Not settings.DesktopGlare : vrBloom.Checked = Not settings.VrBloom : vrGlare.Checked = Not settings.VrGlare
        desktopColourFilter.Checked = Not settings.DesktopColourFilter : vrColourFilter.Checked = Not settings.VrColourFilter
        desktopDepthBlur.Checked = Not settings.DesktopDepthBlur : vrDepthBlur.Checked = Not settings.VrDepthBlur
        vrAntiAliasing.SelectedIndex = Math.Max(0, Array.IndexOf(LauncherSettings.VrAntiAliasingChoices, settings.VrAntiAliasing))
        vrHelmetView.Checked = settings.VrHelmetView : vrFieldOfView.Minimum = LauncherSettings.MinimumFieldOfView(settings.VrHelmetView)
        vrFieldOfView.Value = settings.VrFieldOfView : vrHelmetView.Enabled = settings.VrFieldOfView < 100
        desktopResolution.Items.Clear()
        Dim chosen = New Size(settings.DesktopWidth, settings.DesktopHeight)
        Dim sizes = DesktopDisplay.Resolutions().Append(chosen).Append(Size.Empty).Distinct().OrderBy(Function(s) s.Width).ThenBy(Function(s) s.Height)
        For Each size As Size In sizes
            Dim item As New DesktopResolutionChoice(size)
            desktopResolution.Items.Add(item)
            If size = chosen Then desktopResolution.SelectedItem = item
        Next
        LauncherAppearance.Modern = modern.Checked : LauncherAppearance.Apply(Me)
    End Sub

    Public Function CurrentSettings() As LauncherSettings
        Dim resolution = TryCast(desktopResolution.SelectedItem, DesktopResolutionChoice)
        Return New LauncherSettings With {.ModernInterface = modern.Checked, .RuntimeMode = VrRuntime.Modes(Math.Max(0, runtime.SelectedIndex)), .SteamRuntimeManifest = manifest.Text, .VdxrRuntimeManifest = vdxrManifest.Text, .OtherRuntimeManifest = otherManifest.Text, .DiagnosticLogging = logging.Checked, .ExperimentalVrEnabled = experimental.Checked, .VrRenderScale = renderScale.Value, .HudDistance = hudDistance.Value / 10D, .HudFollowView = hudFollow.Checked, .HudSize = hudSize.Value * 5, .HudUp = hudUp.Value, .HudRight = hudRight.Value, .PerfDisplay = perfDisplay.Checked, .PerfFollowView = perfFollow.Checked, .FlatCarViews = flatCarViews.Checked, .FlatCinematic = flatCinematic.Checked, .FlatMenus = flatMenus.Checked,
            .DesktopAnisotropy = LauncherSettings.AnisotropyLevels(Math.Max(0, desktopAnisotropy.SelectedIndex)), .VrAnisotropy = LauncherSettings.AnisotropyLevels(Math.Max(0, vrAnisotropy.SelectedIndex)), .DesktopBloom = Not desktopBloom.Checked, .DesktopGlare = Not desktopGlare.Checked, .VrBloom = Not vrBloom.Checked, .VrGlare = Not vrGlare.Checked, .DesktopColourFilter = Not desktopColourFilter.Checked, .VrColourFilter = Not vrColourFilter.Checked, .DesktopDepthBlur = Not desktopDepthBlur.Checked, .VrDepthBlur = Not vrDepthBlur.Checked, .VrAntiAliasing = LauncherSettings.VrAntiAliasingChoices(Math.Max(0, vrAntiAliasing.SelectedIndex)), .VrFieldOfView = vrFieldOfView.Value, .VrHelmetView = vrHelmetView.Checked,
            .DesktopWidth = If(resolution Is Nothing, 0, resolution.Size.Width), .DesktopHeight = If(resolution Is Nothing, 0, resolution.Size.Height),
            .DesktopDisplayMode = {"game", "windowed", "fullscreen", "borderless"}(Math.Max(0, desktopMode.SelectedIndex)), .DesktopVSync = {"game", "off", "on"}(Math.Max(0, desktopVSync.SelectedIndex)), .SkipStartupMovies = skipStartupMovies.Checked,
            .RecenterKey = recenterKey, .RecenterModifiers = recenterModifiers, .RecenterDevice = recenterDevice, .RecenterKeepLevel = recenterKeepLevel.Checked,
            .SeatMenuKey = seatMenuKey, .SeatMenuModifiers = seatMenuModifiers, .SeatMenuButton = seatMenuDevice,
            .ToggleVrKey = toggleKey, .ToggleVrModifiers = toggleModifiers, .ToggleVrDevice = toggleDevice, .SeatMenuOnDesktop = seatMenuDesktop.Checked,
            .GraphicsQuality = desktopQuality.Values, .VrGraphicsQuality = vrQuality.Values,
            .LaunchMode = directPicker.Mode, .DirectRoute = directPicker.RouteId, .DirectCar = directPicker.CarCode, .DirectLaps = directPicker.LapCount,
            .DirectOpponents = directPicker.OpponentCount, .DirectOpponentCars = directPicker.OpponentCars, .DirectDifficulty = directPicker.DifficultyLevel, .DirectAfterFinish = directPicker.AfterFinish, .DirectConditions = directPicker.ConditionsId,
            .DirectGearbox = directGearbox, .DirectAbs = directPicker.AssistStates.Abs, .DirectStability = directPicker.AssistStates.Stability,
            .DirectCornerBraking = directPicker.AssistStates.CornerBraking, .DirectThrottle = directPicker.AssistStates.Throttle, .DirectSteering = directPicker.AssistStates.Steering,
            .SeatOffsets = seatPicker.Offsets, .SeatSameForAll = seatPicker.SameForAll, .SeatAllCars = seatPicker.AllCars, .StartInCockpit = seatPicker.StartInCockpit, .SeatOnDesktop = seatPicker.OnDesktop,
            .CockpitSteady = seatPicker.SteadyCamera, .CockpitHideDriver = seatPicker.HidesDriver, .CockpitHideCoDriver = seatPicker.HidesCoDriver, .CockpitSteeringShakeOff = cockpitSteeringShakeOff.Checked, .CockpitWheel = CockpitWheels.Modes(Math.Max(0, cockpitWheel.SelectedIndex)), .CockpitWheelRotation = CInt(cockpitWheelRotation.Value), .DesktopFov = seatPicker.DesktopFieldOfView,
            .RumbleStrength = rumbleStrength.Value * 10, .RumbleEngine = rumbleEngine.Value * 5, .RumbleBraking = rumbleBraking.Value * 5}
    End Function

    Private Sub RememberSavedSettings()
        savedSettings = System.Text.Json.JsonSerializer.Serialize(CurrentSettings())
    End Sub

    Public Function HasUnsavedSettings() As Boolean
        Return savedSettings IsNot Nothing AndAlso savedSettings <> System.Text.Json.JsonSerializer.Serialize(CurrentSettings())
    End Function

    Private Function ConfirmReplaceSettings() As Boolean
        Return MessageBox.Show(Me, "Replace the unsaved changes in the launcher controls? Choose Cancel to keep them; you can save them as a profile first.",
            "Unsaved launcher settings", MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) = DialogResult.OK
    End Function

    ' Asks before restoring defaults (public so the launcher tests can answer it).
    <System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)>
    Public Property ConfirmPrompt As Func(Of String, String, Boolean) = Function(caption, body) MessageBox.Show(Me, body, caption, MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) = DialogResult.OK

    ' Restore graphics defaults / Restore launcher defaults: like loading a profile, this changes the
    ' controls only; Save settings or Launch keeps the result.
    Public Function RestoreDefaults(graphicsOnly As Boolean) As Boolean
        Dim current = CurrentSettings()
        Dim replacement = If(graphicsOnly, LauncherDefaults.Graphics(current), LauncherDefaults.All(current))
        Dim what = If(graphicsOnly, "graphics", "launcher")
        If System.Text.Json.JsonSerializer.Serialize(replacement) = System.Text.Json.JsonSerializer.Serialize(current) Then
            notice.Text = "The " & what & " choices already use their defaults."
            Return False
        End If
        Dim question = If(graphicsOnly,
                      "Set desktop display mode, resolution, VSync, anisotropic filtering and every desktop quality option to Use game setting, every VR quality option to Same as desktop, VR anisotropic filtering to Use game setting, VR anti-aliasing off, VR field of view to 100%, VR render scale to 100%, and bloom, light streaks + lens flares and the colour filter on?",
                      "Reset every launcher choice to its default: appearance, VR runtime, logging, startup, graphics, recenter key and controller button? VR runtime locations, the experimental VR opt-in and seat positions are kept.") &
                   If(HasUnsavedSettings(), " Your unsaved changes in the launcher controls are replaced.", "") &
                   " Nothing is saved until you choose Save settings or Launch; game files and settings profiles are not changed."
        If Not ConfirmPrompt("Restore " & what & " defaults", question) Then Return False
        settings = replacement : ApplySettings()
        If Not graphicsOnly Then InvalidateHeadset()
        RefreshState()
        notice.Text = If(graphicsOnly, "Graphics", "Launcher") & " defaults restored. Use Save settings or Launch to keep them."
        Return True
    End Function

    Public Function LoadSettingsProfile(profile As SettingsProfile, confirmReplace As Func(Of Boolean)) As Boolean
        profile.Validate()
        Dim replacement = profile.Settings.ApplyTo(CurrentSettings())
        If HasUnsavedSettings() AndAlso System.Text.Json.JsonSerializer.Serialize(replacement) <> System.Text.Json.JsonSerializer.Serialize(CurrentSettings()) AndAlso Not confirmReplace() Then Return False
        settings = replacement : ApplySettings()
        InvalidateHeadset() : RefreshState()
        notice.Text = "Loaded profile: " & profile.Name & ". Use Save settings or Launch to keep these choices."
        Return True
    End Function

    Private Sub RefreshState()
        If IsDisposed Then Return
        Dim running = InstallContext.GameRunning()
        Dim pending = New OwnedFileTransaction(context).Pending
        Dim reason = RuntimeCapabilities.ExperimentalReason(context, CurrentSettings())
        ' In Simple view the opt-in sits on Quick start.
        If SimpleViewShown AndAlso Not experimental.Checked Then reason = "Enable experimental VR under VR headset to use Launch VR."
        state.Text = If(busy, "Working…", If(interactive IsNot Nothing, InteractiveSession.OutputStatus(interactive.ReadNativeTail()), If(launchProgress IsNot Nothing, "Starting DiRT 3…", If(pending, "Recovery pending — close DiRT 3, then restore original files.", If(running, "DiRT 3 is running.", If(reason = "", "Ready · experimental VR enabled", reason))))))
        If Not busy AndAlso desktopStartup IsNot Nothing Then state.Text = "DiRT 3 desktop session · DiRT3VR's temporary files will be removed after exit."
        If Not busy AndAlso interactive IsNot Nothing AndAlso interactive.VrStopped Then state.Text = "VR stopped · DiRT 3 runs on the monitor · original files will be restored after exit."
        If background.Active Then background.UpdateStatus(state.Text)
        desktop.Text = If(running AndAlso launchProgress Is Nothing, "Show game", "Launch")
        desktop.Enabled = Not busy AndAlso launchProgress Is Nothing AndAlso (running OrElse Not pending)
        vr.Text = If(interactive IsNot Nothing, "End session", "Launch VR")
        vr.Enabled = Not busy AndAlso (interactive IsNot Nothing OrElse (Not running AndAlso Not pending AndAlso reason = ""))
        stopVrButton.Visible = interactive IsNot Nothing
        stopVrButton.Enabled = Not busy AndAlso interactive IsNot Nothing AndAlso Not interactive.VrStopped
        save.Enabled = Not busy : recover.Enabled = Not busy AndAlso Not running
        tabs.Enabled = Not busy AndAlso interactive Is Nothing AndAlso desktopStartup Is Nothing
        viewPicker.Enabled = tabs.Enabled
        ' Hovering a disabled button says why (disabled buttons show no ordinary tooltip).
        Dim wait = If(busy, "Wait until the current task finishes.", "")
        Dim pendingReason = "Files from an earlier session still need restoring. Use Restore original files first."
        launchTips.Update(desktop, If(running AndAlso launchProgress Is Nothing, "Bring the DiRT 3 window to the front.", "Start the game with your desktop graphics choices and saved driving controls. No headset is required."),
                          If(wait <> "", wait, If(launchProgress IsNot Nothing, "DiRT 3 is starting.", pendingReason)))
        launchTips.Update(vr, If(interactive IsNot Nothing, "Close DiRT 3 and restore the original files.", "Start a temporary experimental VR session."),
                          If(wait <> "", wait, If(running, "Close DiRT 3 first. Launch VR starts it with DiRT3VR's renderer.", If(pending, pendingReason, reason))))
        launchTips.Update(stopVrButton, "Turn VR off and keep playing DiRT 3 on the monitor. Original files are restored when DiRT 3 closes.",
                          If(wait <> "", wait, "VR is already off. DiRT 3 keeps running on the monitor until you close it."))
        launchTips.Update(recover, "Restore the game files changed by an interrupted DiRT3VR session.",
                          If(wait <> "", wait, "Close DiRT 3 first. Its files are restored automatically when it closes."))
        launchTips.Update(save, "Keep the current controls as the launcher's settings for next time, as Launch does. Settings profiles are not changed.", wait)
        probe.Enabled = Not busy AndAlso Not running
        refreshHeadset.Enabled = Not busy AndAlso Not running
    End Sub

    ' Saves from the in-game seat menu go into Controls → Seat while the VR session runs (#bd820b32).
    Private Sub PollSeatMenu()
        Dim channel = If(interactive?.SeatMenu, desktopStartup?.SeatMenu)
        If channel Is Nothing Then Return
        Try
            ShowSeatCommit(SeatChannel.SaveCommit(context, channel))
        Catch ex As IOException
            notice.Text = "The seat position from the in-game menu couldn't be saved: " & ex.Message
        End Try
    End Sub

    Private Sub ShowHudPlacement()
        hudDistance.Value = CInt(settings.HudDistance * 10D) : hudSize.Value = settings.HudSize \ 5 : hudUp.Value = settings.HudUp : hudRight.Value = settings.HudRight
    End Sub

    ' Shows a seat position or HUD placement the in-game menu saved (already on disk) in the launcher; public for the tests.
    Public Sub ShowSeatCommit(commit As SeatCommit)
        If commit Is Nothing Then Return
        Dim clean = Not HasUnsavedSettings()
        If commit.HasSeat Then seatPicker.ApplyCommit(commit)
        If commit.Fov.HasValue Then seatPicker.ApplyFieldOfView(commit.Fov.Value)
        SeatChannel.Apply(settings, commit)
        If commit.Hud IsNot Nothing Then ShowHudPlacement()
        If clean Then RememberSavedSettings()
        Dim fovText = If(commit.Fov.HasValue, "Cockpit field of view (monitor): " & If(commit.Fov.Value = 0, "DiRT 3's own", Math.Abs(commit.Fov.Value) & "° " & If(commit.Fov.Value > 0, "wider", "narrower")) & ".", "")
        Dim hudText = If(commit.Hud Is Nothing, "", "VR HUD: " & commit.Hud.Describe() & ".")
        If commit.HudOnly Then
            notice.Text = "Saved from the in-game menu. " & hudText
            Return
        End If
        notice.Text = If(commit.FovOnly, "Saved from the in-game menu. " & fovText,
                         "Seat position " & If(commit.AllCars, "for every car", "for " & EventCatalog.Current.FindCar(commit.Car).Name) & " saved from the in-game menu: " & commit.Offset.Describe() & "." & If(fovText = "", "", " " & fovText) & If(hudText = "", "", " " & hudText))
    End Sub

    Private Async Sub ObserveInteractive()
        Dim owned = interactive
        Dim failed = False
        Try
            notice.Text = Await owned.WaitAndRestoreAsync()
        Catch ex As Exception
            notice.Text = "DiRT 3 closed. Recovery is pending: " & ex.Message
            failed = True
        Finally
            recenterWatcher?.Dispose() : recenterWatcher = Nothing
            toggleWatcher?.Dispose() : toggleWatcher = Nothing
            seatMenuReader?.Dispose() : seatMenuReader = Nothing
            launchProgress?.Dispose() : launchProgress = Nothing
            If Not IsDisposed AndAlso owned.FinalSeatCommit IsNot Nothing Then ShowSeatCommit(owned.FinalSeatCommit)
            interactive = Nothing
            RefreshState() : LoadDiagnostics() : UpdateLastSession()
        End Try
        FinishBackground(failed)
    End Sub

    Private Async Sub ObserveDesktopStartup()
        Dim owned = desktopStartup
        Dim message As String
        Dim failed = False
        Try
            message = Await owned.WaitAndRestoreAsync()
        Catch ex As Exception
            message = "DiRT 3 closed. File recovery is pending: " & ex.Message
            failed = True
        Finally
            launchProgress?.Dispose() : launchProgress = Nothing
            seatMenuReader?.Dispose() : seatMenuReader = Nothing
            If Not IsDisposed AndAlso owned.FinalSeatCommit IsNot Nothing Then ShowSeatCommit(owned.FinalSeatCommit)
            desktopStartup = Nothing
        End Try
        If Not IsDisposed Then
            notice.Text = message
            RefreshState() : LoadDiagnostics()
            FinishBackground(failed)
        End If
    End Sub

    ' A game session with temporary file changes, or a file operation, is in progress.
    Private Function SessionActive() As Boolean
        Return interactive IsNot Nothing OrElse desktopStartup IsNot Nothing OrElse busy
    End Function

    Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
        If BackgroundHost.KeepsRunningOnClose(SessionActive(), e.CloseReason) Then
            ' DiRT3VR keeps the session and restores the files after the game closes, without its window.
            e.Cancel = True
            SaveWindowPreferences()
            Dim explanation = If(interactive IsNot Nothing OrElse desktopStartup IsNot Nothing,
                                 "DiRT3VR restores the original game files when DiRT 3 closes, then quits.",
                                 "DiRT3VR finishes the current task, then quits.")
            background.Enter(state.Text, explanation)
            Return
        End If
        MyBase.OnFormClosing(e)
        If Not e.Cancel Then SaveWindowPreferences()
    End Sub

    Private Sub SaveWindowPreferences()
        If Not windowReady Then Return
        Dim normal = If(WindowState = FormWindowState.Normal, Size, RestoreBounds.Size)
        Dim preferences = WindowPreferences.Capture(normal, DeviceDpi, lastWindowState = FormWindowState.Maximized)
        preferences.CollapsedSections = collapsedSectionTitles
        preferences.SimpleView = Not viewPicker.Advanced
        preferences.Save(context)
    End Sub

    ' Brings the window back from the notification area, or to the front (also when DiRT3VR is
    ' started again from the Start menu). Public for the second launcher's signal and the tests.
    Public Sub ShowFromBackground()
        If IsDisposed Then Return
        exitTimer.Stop()
        If background.Active Then
            background.Leave()
        Else
            Show()
            If WindowState = FormWindowState.Minimized Then WindowState = If(lastWindowState = FormWindowState.Maximized, FormWindowState.Maximized, FormWindowState.Normal)
            Activate()
        End If
    End Sub

    ' The session ended while the window was hidden: quit once the files are back, or show the problem.
    Private Sub FinishBackground(failed As Boolean)
        If IsDisposed OrElse Not background.Active OrElse SessionActive() Then Return
        Dim pending = True
        Try
            pending = New OwnedFileTransaction(context).Pending
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            ' Unknown: show the window.
        End Try
        If BackgroundHost.QuitsAfterSession(pending, failed) Then
            background.Finish(notice.Text)
            exitTimer.Start()
        Else
            background.Leave()
        End If
    End Sub

    ' Asks what to keep when DiRT 3's graphics settings changed during the session beyond the VR
    ' values (public so the launcher tests can answer it).
    <System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)>
    Public Property GraphicsChoicePrompt As Func(Of GraphicsConflictKind, GraphicsRecoveryChoice) = AddressOf AskGraphicsChoice

    ' Restore original files: restores what it can, then lets the user decide about changed graphics settings.
    ' SteamVR's desktop theater, if a session turned it off and couldn't put it back (#24867b69).
    Private Function RestoreSteamVrTheater() As String
        If Not SteamVrTheater.Pending(context) Then Return ""
        Try
            Dim steamVr = VrRuntime.Resolve("steamvr", settings.SteamRuntimeManifest, settings.VdxrRuntimeManifest)
            Dim note = SteamVrTheater.RestorePending(context, Path.GetDirectoryName(steamVr.ManifestPath))
            Return If(note = "", " SteamVR's desktop theater setting was put back.", " " & note)
        Catch ex As IOException
            Return " SteamVR's desktop theater setting is still off: " & ex.Message
        End Try
    End Function

    Private Async Function RestoreOriginalFilesAsync() As Task(Of String)
        Dim failure As IOException
        Dim theater = RestoreSteamVrTheater()
        Try
            Return If(Await RecoveryWorker.RecoverAsync(context), "Owned session files were restored.", "No launcher file recovery is pending. No game files were changed.") & theater
        Catch ex As IOException
            failure = ex
        End Try
        Dim kind = New OwnedFileTransaction(context).GraphicsConflict()
        If kind = GraphicsConflictKind.None Then Throw failure
        Dim choice = GraphicsChoicePrompt(kind)
        If choice = GraphicsRecoveryChoice.Ask Then Return failure.Message
        Await RecoveryWorker.RecoverAsync(context, choice)
        Return If(choice = GraphicsRecoveryChoice.KeepGameChanges,
                  "Original files restored. DiRT 3's graphics settings keep the changes made during the session, with the display values from before VR.",
                  "Original files restored, including DiRT 3's graphics settings from before the session. The changed version was kept in the recovery folder.")
    End Function

    Private Function AskGraphicsChoice(kind As GraphicsConflictKind) As GraphicsRecoveryChoice
        If background.Active Then background.Leave()
        Dim keep As New TaskDialogCommandLinkButton("Keep the changes made in DiRT 3", "Puts back the resolution, window mode, refresh rate, VSync, anti-aliasing and DirectX settings from before VR. Other graphics settings changed during the session stay.") With {.Enabled = kind = GraphicsConflictKind.Mergeable}
        Dim restore As New TaskDialogCommandLinkButton("Restore all graphics settings from before the session", "DiRT 3's current file is kept as a copy in the recovery folder.")
        Dim later As New TaskDialogCommandLinkButton("Decide later", "The graphics settings stay as they are for now. The other game files are already restored.")
        Dim page As New TaskDialogPage With {
            .Caption = "DiRT3VR", .Icon = TaskDialogIcon.Warning,
            .Heading = "DiRT 3's graphics settings changed during the session",
            .Text = If(kind = GraphicsConflictKind.Mergeable,
                       "Besides the temporary VR display values, other graphics settings changed while DiRT 3 ran (for example in its options menu).",
                       "The graphics settings file is no longer valid settings XML, so only the settings from before the session can be restored."),
            .Buttons = New TaskDialogButtonCollection From {keep, restore, later}}
        Dim result = TaskDialog.ShowDialog(Me, page)
        If result Is keep Then Return GraphicsRecoveryChoice.KeepGameChanges
        If result Is restore Then Return GraphicsRecoveryChoice.RestoreOriginal
        Return GraphicsRecoveryChoice.Ask
    End Function

    ' Stop VR: the headset turns off and DiRT 3 keeps running on the monitor until it is closed.
    Private Sub StopVrKeepPlaying()
        If interactive Is Nothing OrElse busy Then Return
        SafeAction(Sub() notice.Text = interactive.StopVr())
        RefreshState()
    End Sub

    ' End session from the notification area: close DiRT 3; the files are restored afterwards.
    Private Async Sub EndSession()
        If busy Then Return
        If interactive IsNot Nothing Then
            Dim owned = interactive
            Await ActionAsync(Async Function()
                                  notice.Text = Await owned.StopAsync()
                              End Function)
        ElseIf desktopStartup IsNot Nothing Then
            SafeAction(Sub() notice.Text = desktopStartup.RequestExit())
        End If
    End Sub

    Private Sub LoadDiagnostics()
        Try
            If Not File.Exists(context.DiagnosticsPath) Then
                diagnostics.Text = "No report yet." & Environment.NewLine & context.DiagnosticsPath
            ElseIf New FileInfo(context.DiagnosticsPath).Length > 1024 * 1024 Then
                diagnostics.Text = "The report is too large to display. Open logs to inspect it."
            Else
                SafeFiles.NoLinks(context.DiagnosticsPath)
                diagnostics.Text = File.ReadAllText(context.DiagnosticsPath)
            End If
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            diagnostics.Text = "Could not read the diagnostic report: " & ex.Message
        End Try
    End Sub

    Private Async Function ActionAsync(action As Func(Of Task)) As Task
        If busy Then Return
        busy = True : actionFailed = False : RefreshState()
        Try
            Await action()
        Catch ex As Exception
            actionFailed = True
            If Not IsDisposed Then
                notice.Text = ex.Message
                probeStatus.Text = If(probeStatus.Text.StartsWith("Checking", StringComparison.Ordinal), "Runtime check did not finish: " & ex.Message, probeStatus.Text)
                LoadDiagnostics()
            End If
        Finally
            busy = False : RefreshState()
        End Try
        ' Closed while working (for example during Launch VR): continue, show the error, or quit.
        FinishBackground(actionFailed)
    End Function

    Private Sub SafeAction(action As Action)
        Try
            action()
        Catch ex As Exception
            notice.Text = ex.Message
        End Try
    End Sub

    ' Slider labels for low..high in steps of step percent; zero reads as zeroLabel when given.
    Private Shared Function RumbleLabels(low As Integer, high As Integer, stepPercent As Integer, zeroLabel As String) As String()
        Return Enumerable.Range(low, high - low + 1).Select(Function(value) If(value = 0 AndAlso zeroLabel <> "", zeroLabel, (value * stepPercent).ToString(Globalization.CultureInfo.CurrentCulture) & "%")).ToArray()
    End Function

    Private Shared Function Info(text As String, Optional bold As Boolean = False) As Label
        Dim label As New Label With {.Text = text, .AutoSize = True, .UseMnemonic = False, .Margin = New Padding(0, 4, 0, 12)}
        If bold Then label.Font = New Font("Segoe UI", 11, FontStyle.Bold)
        Return label
    End Function

    Private Shared Sub RefreshLabelWidths(parent As Control)
        For Each child As Control In parent.Controls
            If TypeOf child Is Label AndAlso child.AutoSize Then child.MaximumSize = New Size(Math.Max(1, parent.ClientSize.Width - parent.Padding.Horizontal - child.Margin.Horizontal), 0)
            RefreshLabelWidths(child)
        Next
    End Sub

    ' The instructions, one topic per subject; each tab's Instructions link opens its own topic.
    Public Function HelpTopics() As IReadOnlyList(Of HelpTopic)
        Dim recenter = RecenterShortcut.Describe(recenterKey, recenterModifiers)
        Return {
            New HelpTopic(HelpStart,
                "DiRT3VR " & BuildVersion & " — Research build." & vbCrLf & vbCrLf &
                "Launch starts DiRT 3 Complete Edition on your monitor with the desktop choices under Graphics. Choose your career, event, car and track in the game's own menus. Steam must be running with access to the game. Driving controls and saves stay managed by DiRT 3." & vbCrLf & vbCrLf &
                "Launch VR starts an experimental VR session (see " & HelpVr & "). While DiRT 3 runs, Launch becomes Show game, which brings the game window to the front." & vbCrLf & vbCrLf &
                "Save settings keeps the current controls as the launcher's settings for next time, as Launch does. It never changes the game or a settings profile." & vbCrLf & vbCrLf &
                "The ? button opens this window: updates at the top, these topics below. The Instructions link on each tab opens that tab's topic. The Simple | Advanced switch beside it shows the essentials on one page or every option (see " & HelpViews & ")." & vbCrLf & vbCrLf &
                "Features added since the last release carry a yellow " & NewFeatures.Mark & " mark in development and experimental builds; stable releases don't show it, and the next version drops it."),
            ViewsTopic(),
            New HelpTopic(HelpDirect,
                "Launcher → Launch mode → Direct practice starts DiRT 3 straight on a route with your car, without its menus, through the game's own benchmark start; DiRT3VR's renderer keeps the car under your control." & vbCrLf & vbCrLf &
                "Choose the discipline (rally, rallycross, trailblazer, gymkhana or Land Rush), the location and route, and the car. Cars are those of the route's discipline; Show cars from other disciplines lists the rest, which are untested. Search finds cars by name, code or class, and Class narrows the list." & vbCrLf & vbCrLf &
                "Laps (1 to 5) apply to circuits (rallycross and Land Rush); point-to-point stages are one run. Direct practice works with Launch (on the monitor) and Launch VR." & vbCrLf & vbCrLf &
                "Gymkhana has the trick layouts in Los Angeles and Monaco, where you have 90 seconds to score points, and the DC Compound at Battersea, where you drive freely, as in DiRT 3's Joyride. A joyride has no finish: press Esc and choose Retire to end it. Both are driven alone." & vbCrLf & vbCrLf &
                "Conditions lists the weather and time of day DiRT 3 has for the chosen route, with its own names (Morning, Sun; Evening, Sun; Night; Wet; Rain; Snow; Fog). The default is the one a direct start takes by itself; another choice applies only to the direct start, not to races you start later from DiRT 3's menus." & vbCrLf & vbCrLf &
                "On circuits you can add up to 7 AI opponents; you start from the back of the grid. Opponent cars: Same class as my car (the default), Mixed (any car of the route's discipline) or My car's model; opponents avoid your own model unless nothing else fits (Land Rush has one truck and one buggy, so there Same class races your own model and Mixed the other vehicle). Difficulty: DiRT 3's default, or Level 0 (easiest) to Level 5 (hardest) for this session; DiRT 3 shows these levels as stars. Stages are driven alone." & vbCrLf & vbCrLf &
                "A direct start doesn't load your DiRT 3 profile, so the game uses its own defaults there, not what you set in its menus: the controls preset for your wheel or pad, default difficulty and default assists. Assists in the picker and Gearbox in Driving controls set those for direct practice (DiRT 3's defaults: ABS on, the other assists off, automatic gears); the racing line can't be shown in a direct start. Launcher controls for your wheel are being worked on." & vbCrLf & vbCrLf &
                "Direct practice starts in the view you last chose with DiRT 3's Change View; the monitor and VR each remember their own. Until you choose one, Launch VR starts in the cockpit and Launch in the chase view. With Controls → Seat → Start races in the cockpit view on, Launch VR always starts in the cockpit." & vbCrLf & vbCrLf &
                "After the finish line DiRT 3 shows the finish camera and your time for a few seconds. Then, with After the finish on Quit to desktop (the default), it closes by itself, so launch again for another run; on Return to DiRT 3's menus it goes to its main menu and you play on as in a normal launch (careers, events, another race), until you quit DiRT 3. There is no results screen. During the run, Esc opens DiRT 3's pause menu as in any race: Restart (then confirm) puts you back on the start line, and Retire (then confirm) ends the run and DiRT 3 closes. End session (Launch VR) also stops it. The short config file it writes into the game folder, dirt3vr-direct.xml, is removed with DiRT3VR's other temporary changes, and DiRT 3's benchmark result file is deleted afterwards." & vbCrLf & vbCrLf &
                "Normal launch keeps DiRT 3's menus for careers, events and multiplayer."),
            New HelpTopic(HelpStartup,
                "Launcher → Skip startup logo movies temporarily replaces the AMD and DiRT 3 logo movie states for desktop and VR launches. Copyright, Press Start and other movies remain." & vbCrLf & vbCrLf &
                "The original startup file is backed up first and restored when the game exits, also when you close this window during the session (DiRT3VR then waits in the notification area)." & vbCrLf & vbCrLf &
                "Leave skipping off for multiplayer until compatibility is checked."),
            New HelpTopic(HelpVr,
                "Advanced → Enable experimental VR (on by default) turns on the VR session when this package supports it. Choose VDXR (through Virtual Desktop), SteamVR or another OpenXR runtime under Settings → VR runtime. " & RuntimeCapabilities.SteamVrNote & " Close other VR games first." & vbCrLf & vbCrLf &
                "All rendered 3D camera views use stereo and headset tracking, including cockpit, bonnet, bumper, chase and replay. Loading screens, movies and frames without a 3D scene use a virtual screen, and recognized HUD and menu draws use a transparent panel 2 metres away. Camera transitions are still experimental." & vbCrLf & vbCrLf &
                "Show FPS and GPU usage in the headset (Graphics → VR HUD, off by default) adds a small display below straight ahead, or in front of you when it follows the view. Each VR session also measures its frame rate; Graphics → VR rendering shows the last one (median and low FPS, GPU usage, and whether the GPU or CPU held it back)." & vbCrLf & vbCrLf &
                "Flat screen in VR (Graphics, all off by default) shows chosen views on the flat screen in front of you instead of in stereo, as Toggle VR does: car views outside the cockpit (chase, bonnet, bumper), cinematic cameras (race intros and replay cameras), and 3D menu backgrounds. The cockpit view always stays 3D. A replay's chase view counts as a car view." & vbCrLf & vbCrLf &
                "Recommend for this PC (Graphics → Quality) reads the last VR session's measured frame rate. If that session ran the same VR quality on the same headset, it lowers the VR render scale when the GPU held the frame rate back, raises it by 10% when the GPU had plenty to spare, keeps it when the CPU was the limit (lowering it wouldn't help), or picks VR Balanced or Potato / Low-End when Ultra or the lowest scale was still too heavy. It changes only the controls; Undo preset brings them back, and nothing is kept until Save settings or Launch. Without a measured session it asks you to drive one first." & vbCrLf & vbCrLf &
                "Graphics → VR HUD moves that panel from 1 to 5 metres away; it keeps the same size in your view, so only how far away it seems changes. Size, Height and Sideways change how large it is and where it sits. To place it while driving, open the seat menu and press H, or Y on an Xbox controller. Follow view keeps it in front of you as you turn your head; off (the default), it stays where you last recentered." & vbCrLf & vbCrLf &
                "DiRT 3's motion blur is switched off for VR sessions: in the headset every head movement counts as camera movement, so it smeared the nearest ground and objects. DiRT3VR writes the game's postprocess\effects.xml with the blur lengths at zero for the session and restores it after exit; desktop play keeps the game's motion blur." & vbCrLf & vbCrLf &
                ExperimentalFiles.ProfileDescription & vbCrLf & vbCrLf &
                "If an OpenXR add-on such as ReShade or the OBS mirror stops VR from starting, Launch VR names it and offers Disable and retry, which turns it off for DiRT 3 only. Turn it back on under Settings → VR runtime → OpenXR add-ons…." & vbCrLf & vbCrLf &
                "If DiRT 3 starts without DiRT3VR's renderer, the launcher says why once the game window is up: its d3d11.dll was removed (usually by antivirus) or replaced by another mod, Windows' 'prefer system32 images' rule applied, or Windows used its own copy (install the Visual C++ 2015-2022 Redistributable, x86)."),
            New HelpTopic(HelpSession,
                "Stop VR turns the headset off and keeps DiRT 3 running on the monitor, with the temporary VR graphics settings until it closes. End session closes DiRT 3. Either way the original files are restored after DiRT 3 closes." & vbCrLf & vbCrLf &
                "Closing this window during a session keeps DiRT3VR in the notification area next to the clock (it may be under the ^ arrow). Right-click its icon to open the window, stop VR or end the session. When DiRT 3 closes and the files are restored, DiRT3VR quits by itself; if something needs your attention, the window comes back instead." & vbCrLf & vbCrLf &
                "Starting DiRT3VR again, for example from the Start menu, opens the running window instead of a second launcher." & vbCrLf & vbCrLf &
                "Windows can sign out or shut down during a session. Use Restore original files on the next start."),
            New HelpTopic(HelpGraphics,
                "Bloom, Light streaks and lens flares, and Colour filter use Off checkboxes for Desktop and VR rendering. Tick Off to disable an effect. By default they are unchecked and the effects are on, as in DiRT 3." & vbCrLf & vbCrLf &
                "Graphics → VR rendering → Steady cockpit camera in VR (on by default): DiRT 3 moves the cockpit camera by itself with G-forces, acceleration, bumps and hard hits. In the headset your own head already moves the view, so Launch VR turns these effects off for the session." & vbCrLf & vbCrLf &
                "Graphics → VR rendering → Cockpit steering-wheel shake → Off (Experimental) removes the game's artificial wheel twitch in desktop and VR cockpit animation. Checked by default; unchecked keeps the game's animation. It keeps the original steering range, handling and force feedback. Save and relaunch to apply. Launch on the monitor installs DiRT3VR's renderer for the session and removes it after exit." & vbCrLf & vbCrLf &
                "Desktop: display mode, resolution and VSync for Launch. Use game setting leaves that option unchanged. Borderless fills the main display at its current resolution. Desktop choices stay in the game's graphics file; an exact backup is saved under desktop-backups in the preferences folder before each change." & vbCrLf & vbCrLf &
                "VR rendering: one VR render scale from 50% to 300%. At 100% the scene matches the connected headset's recommended resolution per eye; output stays at that recommendation while the slider changes scene detail. Refresh headset resolution shows the detected sizes. The launcher checks the headset again before every VR launch and refuses unsupported sizes." & vbCrLf & vbCrLf &
                "Anisotropic filtering, under Desktop and under VR rendering, sharpens road and ground textures seen at an angle. DiRT 3 has no option for it, so a choice other than Use game setting is applied by DiRT3VR's renderer: Off is plain trilinear filtering, 2× to 16× are stronger. On the monitor this installs the renderer for that Launch session, without VR, and removes it after DiRT 3 closes." & vbCrLf & vbCrLf &
                "Bloom and Light streaks and lens flares, under Desktop and under VR rendering, are on as in DiRT 3. Bloom is the glow added around bright areas; light streaks and lens flares are the blue streak and the flares around the sun, which in VR each eye draws on its own. DiRT 3 has no option for either, so turning one off edits DiRT 3's post-processing effect files for that session (postprocess\effects.xml, and for bloom tracks\generic\effects.xml and night_effects.xml) and puts them back after DiRT 3 closes, like DiRT3VR's other temporary changes. In daytime driving bloom adds little; the glare around the sun is the streaks and flares." & vbCrLf & vbCrLf &
                "Colour filter, under Desktop and under VR rendering, is on as in DiRT 3: each track has a colour palette that tints the picture, on most tracks towards green or cyan. Each track also mixes in a tint colour of its own and turns its colours down. Turned off, DiRT3VR gives every palette neutral colours, turns each track's tint off and its colours back to full saturation for that session (postprocess\palettes.pssg and postprocess\effects.xml), and puts the files back after DiRT 3 closes. Contrast, bloom, light streaks and the rest of the lighting stay as chosen." & vbCrLf & vbCrLf &
                "Depth blur, under Desktop and under VR rendering, is on as in DiRT 3: the pre-race and replay cameras keep about 100 to 300 metres sharp and blur the land and trees beyond. The driving views have no depth blur. Off sets DiRT 3's depth of field strength to 0 in postprocess\effects.xml for that session and puts the file back after DiRT 3 closes." & vbCrLf & vbCrLf &
                "Anti-aliasing under VR rendering smooths jagged edges in the headset with DiRT 3's own MSAA: Off (as before), 2× or 4×. 2× costs about 7% of the frame rate and 4× about 12% (Lens's measurement on an RTX 4080 SUPER), so lower the render scale if the frame rate drops; Recommend for this PC only uses a session that ran with the same anti-aliasing." & vbCrLf & vbCrLf &
                "Field of view under VR rendering keeps 70% to 100% of each eye's view: below 100% the edges are cut off and DiRT 3 renders that many fewer pixels, without stretching the picture, to save GPU time. Helmet view cuts only the top and bottom, like looking out of a helmet, and goes down to 50% (a real helmet cuts the view to about 50% to 60%); unticking it moves a lower value back up to 70%. Recommend for this PC only uses a session with the same field of view." & vbCrLf & vbCrLf &
                "Below it, Last VR session shows the headset refresh rate (when the runtime reports it) and whether DiRT 3 rendered the scene size DiRT3VR asked for, read from that session's log." & vbCrLf & vbCrLf &
                "Quality has separate Desktop and VR columns. Choose one of DiRT 3's presets or set each option; the preset shows Custom when the options match none of them. The values are DiRT 3's DirectX 11 options; Medium is the game's default." & vbCrLf & vbCrLf &
                "Desktop quality is written into DiRT 3's graphics file at every launch, so options not set to Use game setting replace changes made in the game's own menu. VR quality is applied only while a VR session runs, with DiRT3VR's other temporary changes, and undone afterwards; options on Same as desktop use the desktop choice." & vbCrLf & vbCrLf &
                "Quick VR presets: Potato / Low-End sets VR quality to Ultra Low and VR render scale to 70%; VR Balanced keeps High's look with the crowd one step lower. Undo preset brings back the controls from before the last preset, until you change an option or the render scale yourself." & vbCrLf & vbCrLf &
                "Restore graphics defaults sets the desktop, anisotropic filtering and quality choices to Use game setting, VR anti-aliasing off, the VR field of view and the render scale to 100%, and bloom, light streaks + lens flares, the colour filter and depth blur on. It asks first and changes only the controls until Save settings or Launch."),
            New HelpTopic(HelpControls,
                "Use your existing keyboard, controller or wheel bindings in DiRT 3." & vbCrLf & vbCrLf &
                "Driving controls… binds your wheel, pedals, shifter, controller and keys for direct practice, with Launch and Launch VR. A direct start doesn't load your DiRT 3 profile, so DiRT3VR reads the controls saved in it (from Steam's copy of your DiRT 3 save, never changed) and direct practice starts from those: actions you don't bind here keep your own DiRT 3 binding. With Direct practice starts from my DiRT 3 controls off, or without a saved profile, DiRT 3 uses its default preset for each device. DiRT 3 saves control changes only when you leave its Controls menu and quit through its menus; ending the session or closing the window can lose them. It also skips the Press Start screen, where DiRT 3 normally picks your controller, so DiRT3VR gives the player one device: the one you pick under Drives with, else the device you bound steering to (or the one with most bindings), since DiRT 3 drives with one device per player; without bindings here DiRT 3 picks the keyboard. Gearbox chooses automatic gears (DiRT 3's default), sequential, H-pattern or H-pattern with clutch for direct practice; Save keeps it with the bindings. The Binding wizard asks for the essentials (steering, pedals, clutch, handbrake, gear up and down, change view, look back and pause), then offers the H-pattern shifter, flashback and replays, menus, and look and horn; Skip keeps an action's current binding, and only finished groups are kept. Key… and Device… rebind one action, Calibrate… sets an axis's direction, dead zone and saturation, Wheel rotation… sets how far you turn your wheel for full steering lock (your wheel's rotation and the rotation you want in DiRT 3 set the steering saturation), and Xbox preset loads DiRT 3's own Xbox controller layout. Presets save and load whole binding sets. For each bound device the session writes a complete action map (DiRT 3's own map for that device with your bindings in place) and lists it in actionmap\actionMapPaths.xml; both are removed after exit, like DiRT3VR's other temporary changes. Two identical devices share one map, as DiRT 3 tells devices apart by name. Also in Normal launches (on by default) writes the same maps for Normal launches; there DiRT 3 loads your profile and still picks your controller at its Press Start screen, so press a button on the wheel or controller you want to drive with." & vbCrLf & vbCrLf &
                "Live input and force feedback shows your wheel, pedals, shifter and controllers as Windows reports them and tests rumble or force feedback on each one. It reads devices without taking them over and changes no game or Windows setting. Close DiRT 3 before testing force feedback." & vbCrLf & vbCrLf &
                RumbleHelp & vbCrLf & vbCrLf & RumbleEffectsHelp & vbCrLf & vbCrLf &
                "Cockpit steering wheel (Default by default): " & CockpitWheelHelp & " Your wheel's rotation: " & CockpitWheelRotationHelp & vbCrLf & vbCrLf &
                recenter & " recenters the headset view while DiRT 3 is in front. To change it, click the key under VR and seat controls and press another key, optionally with Ctrl, Alt or Shift; Esc cancels. DiRT 3 still receives the key, so pick one the game doesn't use. Alt+Tab, Alt+F4 and Ctrl+Alt+Delete are reserved." & vbCrLf & vbCrLf &
                "Bind a button… adds a controller, wheel or button-box button, or a D-pad / hat direction, as another way to recenter. During VR the launcher watches it only while DiRT 3 is in front, without taking the device over. Clear removes it." & vbCrLf & vbCrLf &
                "Toggle VR key (F6 by default) switches the headset between VR and a flat screen in front of you while DiRT 3 is in front, for a view that looks wrong or uncomfortable; press it again to go back. Every VR session starts in VR. Toggle VR button adds a controller, wheel or button-box button for the same, watched like the recenter button. No key removes the key. DiRT 3 also receives the key or button, so pick one the game doesn't use (F9 is its Replay UI key)." & vbCrLf & vbCrLf &
                "Keep the horizon level when recentering is on by default: recentering turns the view to face forward but leaves pitch and roll alone. Turn it off if your headset sits tilted; the key or button then also makes the way you hold your head level. The automatic centering at the start of VR always keeps the horizon level." & vbCrLf & vbCrLf &
                "Seat moves your eye point in the cockpit, for each car, up to 50 cm in each direction: sideways (+ left), height and forward. Pick the car (cars with their own position say adjusted), move the sliders, and Reset this car to go back to DiRT 3's seat. Same position for all cars uses one position everywhere. Launch VR writes each adjusted car's camera file (cars\models\<car>\cameras.xml) for the session and restores it after exit, like DiRT3VR's other temporary changes; a car whose camera file isn't in the expected format keeps its own seat, and the launcher names it. Also when playing on the monitor (off by default) does the same for Launch, including direct practice on the monitor; without it desktop play keeps DiRT 3's seat. Seat positions stay with this PC: settings profiles and Restore launcher defaults keep them." & vbCrLf & vbCrLf &
                "Seat menu key (Tab by default, as in DiRT2VR) opens a seat menu in the headset during Launch VR; press it again to save and close. In the menu the arrows move the seat (hold Shift to move sideways), Enter saves and Esc cancels; on an Xbox controller the D-pad, X, A and B do the same, and on a wheel or button box its first hat moves the seat. Seat menu button adds a controller, wheel or button-box button that opens the menu too; the launcher reads it only while DiRT 3 is in front, without taking the device over. What you save is kept under Seat. No key removes the key; without a key or button there is no menu. Seat menu on the monitor too (off by default) opens the same menu over the game when you play with Launch: DiRT3VR's renderer is installed for that session and removed after exit, and there PgUp / RB and PgDn / LB also change the cockpit field of view, saved as Cockpit field of view (monitor). DiRT 3 also receives the key or button that opens the menu, so pick one the game doesn't use." & vbCrLf & vbCrLf &
                "Cockpit field of view (monitor) makes the cockpit view wider or narrower when you play on the monitor, by up to 30° wider or 20° narrower than each car's own (50–55° in DiRT 3). Launch writes it into every installed car's camera file for the session and restores it after exit, as for the seat. VR always uses your headset's own field of view." & vbCrLf & vbCrLf &
                "Hide the driver in VR and Hide the co-driver in VR (off by default) hide those models in the cockpit view. Both are restored after exit with the seat changes." & vbCrLf & vbCrLf &
                "Start races in the cockpit view (off by default): DiRT 3 switches to the chase view at a race start. For the VR session DiRT3VR's renderer keeps the race in the cockpit view instead, so races start in the cockpit and Change View still reaches the chase, bumper and bonnet views. Nothing is hidden, and the camera files aren't changed for it."),
            New HelpTopic(HelpRuntime,
                "Settings → Check runtime and headset runs a small 32-bit OpenXR check without starting the game. A successful check does not mean VR driving is ready." & vbCrLf & vbCrLf &
                "Choose VDXR, SteamVR or another OpenXR runtime explicitly, or OpenXR (system default) to use whichever 32-bit OpenXR runtime your headset software has set active on this PC (VDXR when Virtual Desktop is active, SteamVR when SteamVR is), as DiRT2VR does. The selected runtime is used only by DiRT3VR's own processes; DiRT3VR never changes your system OpenXR default. Each runtime needs its own check. Browse to the selected runtime file if it is installed elsewhere." & vbCrLf & vbCrLf &
                "Other OpenXR runtime is for headsets with their own OpenXR runtime instead of Virtual Desktop or SteamVR. Browse to that runtime's .json manifest. DiRT 3 is a 32-bit game, so the runtime must include a 32-bit part; the launcher refuses a 64-bit-only runtime. Check runtime and headset shows whether the headset answers. Only VDXR and SteamVR have been tried with DiRT3VR so far, so please report how another runtime works." & vbCrLf & vbCrLf &
                "OpenXR add-ons… lists the add-ons turned off for DiRT 3 and turns them back on."),
            New HelpTopic(HelpSettings,
                "Modern / Classic follows Windows light, dark and high-contrast preferences." & vbCrLf & vbCrLf &
                "Settings profiles keep named copies of the desktop, graphics quality, VR, startup, appearance, logging and recenter-key choices for this installation. Save as new profile and Overwrite profile store the current controls in a profile without saving the launcher's settings. Load copies a profile into the controls and asks before replacing unsaved edits; nothing is saved until Save settings or Launch. Rename uses the Name field, Delete removes the selected profile, Import adds a JSON profile without loading it, and Export writes the selected saved profile. Game saves, local paths and controller buttons are not included." & vbCrLf & vbCrLf &
                "Restore launcher defaults resets every launcher choice except the VR runtime locations and the experimental VR opt-in. It asks first and changes only the controls until Save settings or Launch." & vbCrLf & vbCrLf &
                "Choose game folder switches to another DiRT 3 Complete Edition installation. Close DiRT 3 first."),
            New HelpTopic(HelpRestore,
                "For a session DiRT3VR temporarily installs its renderer (d3d11.dll) and changes the game's graphics and CPU restriction files, plus the startup file when logo skipping is on. It records the originals first and restores them when DiRT 3 closes. Read-only files stay read-only." & vbCrLf & vbCrLf &
                "Restore original files does the same by hand, for example after Windows shut down during a session. It only handles this launcher's recorded changes. A file changed by something else (another mod, a game update or repair) is left as it is and reported, and the other files are still restored." & vbCrLf & vbCrLf &
                "DiRT 3 rewrites its resolution and refresh rate when it starts in VR. In that case the graphics settings from before VR come back automatically, and the game's version is kept in the recovery folder. If other graphics settings changed too, for example in the game's options menu, it asks whether to keep those changes (the display values from before VR come back) or restore all settings from before the session." & vbCrLf & vbCrLf &
                "Every result is written to logs\recovery.json."),
            New HelpTopic(HelpUpdates,
                "Installed versions check GitHub Releases once at startup and show Update available next to ?. Check for updates checks now; development and test builds don't check on their own." & vbCrLf & vbCrLf &
                "Download and install verifies the installer against GitHub's SHA-256 before Setup runs, restores any pending game files first, and closes the launcher so Setup can update it. Include experimental releases offers test builds too, and Return to stable… goes back to the latest stable release."),
            New HelpTopic(HelpFiles,
                "Preferences and diagnostics: " & context.UserRoot & vbCrLf & vbCrLf &
                "Open logs opens that folder. It holds the launcher settings, settings profiles, desktop-backups, the recovery folder and the logs, including one session-… folder per VR session. Startup results and failures are always recorded there. Advanced → Latest diagnostic report shows the most recent report." & vbCrLf & vbCrLf &
                "Old data is removed automatically, at most once a day: VR session folders (with their F8 captures) and the records and backups of recoveries that finished, once they are older than 30 days. The newest 10 of each are always kept, and nothing is removed while recovery is pending or DiRT 3 is running. logs\cleanup.json says what was removed." & vbCrLf & vbCrLf &
                "Settings → Diagnostics → Diagnostic logging adds a presentation trace to the next VR session's log (metadata only, at most 180 seconds or 512 records). Leave it off unless you are asked for diagnostics." & vbCrLf & vbCrLf &
                "The status line and messages above the buttons can be selected and copied (Ctrl+A, Ctrl+C or right-click) to paste into a report."),
            New HelpTopic(HelpAbout,
                "DiRT3VR " & BuildVersion & " adds VR to Steam DiRT 3 Complete Edition. It is a research build: interactive VR works with VDXR and, new and still being checked, SteamVR and other OpenXR runtimes; broader visual and gameplay validation is ongoing." & vbCrLf & vbCrLf &
                "Source and releases: https://github.com/preseznik/DiRT3VR" & vbCrLf & vbCrLf &
                "The native WinForms layout and appearance are adapted from DiRT2VR, with yellow DiRT3VR accents. Instructions as topics, recentering with a controller, live input, update checks and the notification-area session follow DiRT2VR and GRID2VR.")}
    End Function

    Public Const HelpDirect As String = "Direct practice"
    Public Const HelpStart As String = "Getting started", HelpStartup As String = "Startup logo skipping", HelpVr As String = "Experimental VR",
        HelpSession As String = "During a session", HelpGraphics As String = "Graphics", HelpControls As String = "Controls and recentering",
        HelpRuntime As String = "VR runtime and headset check", HelpSettings As String = "Settings, profiles and defaults",
        HelpRestore As String = "Restoring original files", HelpUpdates As String = "Updates", HelpFiles As String = "Files and logs", HelpAbout As String = "About DiRT3VR"

    ' Controller rumble (#91571fbe), under Controls → General and in the Controls topic.
    Private Const RumbleHelp As String = "Controller rumble makes DiRT 3's own Xbox controller rumble stronger, since the game's is weak: 100% is the game's own, 300% by default, up to 400%. Turning vibration off in DiRT 3 still turns the game's rumble off. With a strength other than 100%, or engine or braking rumble on, Launch installs DiRT3VR's renderer for the session too and removes it after exit."
    Private Const RumbleEffectsHelp As String = "Engine and Braking add rumble DiRT 3 doesn't have, made from its motion telemetry: Engine hums with the revs and pulses at the rev limiter, Braking rumbles as you brake at speed, with a fast pulse when the wheels lock. Off turns either off (40% and 60% by default). Only a controller you drive with gets them: one DiRT 3 rumbles, or whose buttons, sticks or triggers you used in the last 20 seconds. Launch VR turns DiRT 3's motion telemetry on for the session and keeps it on this PC. If your own UDP telemetry is on (for SimHub or a motion rig) with extradata 3, DiRT3VR reads it and still sends it on; on the monitor, engine and braking rumble need that own telemetry. With D-BOX's software installed, DiRT 3's D-BOX motion output is left as it is, and there is no engine or braking rumble. The session log says where the telemetry came from."

    ' An Instructions link that opens one topic.
    Private Function TopicLink(topic As String) As LinkLabel
        Dim link = HelpLink(Sub() ShowHelp(topic))
        link.Tag = topic : link.AccessibleName = "Instructions: " & topic
        Return link
    End Function

    Private Sub ShowHelp(Optional topic As String = Nothing)
        Dim changed = False
        Using form As New AboutForm(context, HelpTopics(), availableUpdate, blocker:=AddressOf UpdateBlocker, initialTopic:=topic) With {.Font = Font}
            AddHandler form.UpdatePreferenceChanged, Sub()
                                                         changed = True : availableUpdate = Nothing : updateNotice.Visible = False
                                                     End Sub
            form.ShowDialog(Me)
        End Using
        If changed AndAlso Not IsDisposed Then
            Dim recheck = StartupUpdateCheckAsync()
        End If
    End Sub

    ' Asks before turning an OpenXR add-on off for DiRT 3 when it stops VR from starting.
    Private Function ConfirmLayerBypass(request As VrLayerRecoveryRequest) As VrLayerRecoveryChoice
        If background.Active Then background.Leave() ' The question needs the window, also when it was closed during Launch VR.
        Return VrLayerRecoveryForm.Confirm(request, Me)
    End Function

    Private Sub UpdateLayerSummary()
        Dim names = VrLayerPreferences.Load(context).Bypasses.Select(Function(layer) layer.DisplayName).ToArray()
        layerSummary.Text = If(names.Length = 0, "OpenXR add-ons (such as ReShade or the OBS mirror) that stop VR from starting can be turned off for DiRT 3 when you launch VR. None are turned off now.",
                               "Turned off for DiRT 3: " & String.Join(", ", names) & ". Other apps still use them.")
    End Sub

    ' Setup needs DiRT 3 closed and the original files back.
    Private Function UpdateBlocker() As String
        If interactive IsNot Nothing OrElse desktopStartup IsNot Nothing OrElse launchProgress IsNot Nothing OrElse busy Then Return "Close DiRT 3 and wait until the launcher has restored the original files, then update."
        Return ""
    End Function

    ' Installed packages check GitHub Releases once at startup; development and test builds don't.
    Private Async Function StartupUpdateCheckAsync() As Task
        If Not UpdateService.IsInstalledPackage(context) Then Return
        Await CheckForUpdateAsync(AddressOf CheckReleaseAsync)
    End Function

    Private Async Function CheckReleaseAsync(token As Threading.CancellationToken) As Task(Of ReleaseUpdate)
        Using client = UpdateService.CreateClient()
            Return Await New UpdateService(client).CheckAsync(BuildInfo.Version, UpdatePreferences.Load(context).IncludeExperimentalReleases, token)
        End Using
    End Function

    ' Quiet: a failed check, or no public releases yet, shows nothing (public for the launcher tests).
    Public Async Function CheckForUpdateAsync(check As Func(Of Threading.CancellationToken, Task(Of ReleaseUpdate))) As Task
        Dim result As ReleaseUpdate
        Try
            result = Await check(lifetime.Token)
        Catch ex As Exception
            Return
        End Try
        If IsDisposed OrElse result Is Nothing Then Return
        If result.IsExperimental AndAlso Not UpdatePreferences.Load(context).IncludeExperimentalReleases Then Return
        availableUpdate = result
        updateNotice.Text = "Update available: " & result.Version.Text
        updateNotice.Visible = True
        tips.SetToolTip(updateNotice, result.Describe() & " is available. Click to download and install it.")
    End Function

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing AndAlso Not resourcesDisposed Then
            resourcesDisposed = True
            lifetime.Cancel() : lifetime.Dispose()
            timer.Dispose() : tips.Dispose() : launchProgress?.Dispose() : recenterWatcher?.Dispose() : seatMenuReader?.Dispose() : toggleWatcher?.Dispose()
            exitTimer.Dispose() : background.Dispose() : launchTips.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub
End Class
