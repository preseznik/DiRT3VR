Imports System.Xml
Imports System.Xml.Linq

' Controller rumble (#91571fbe, ported from GRID Autosport VR 0.2.16; the renderer side is src/rumble.h): DiRT 3's own
' Xbox controller rumble made stronger, and engine and braking rumble made from DiRT 3's motion telemetry. The renderer
' gets DIRT3VR_RUMBLE=PERCENT when the strength isn't the game's own and DIRT3VR_RUMBLE_FX=ENGINE,BRAKE,PORT,MODE when
' engine or braking rumble has telemetry to come from.
'
' The telemetry comes from the player's <motion> element in hardware_settings_config.xml as it is before the session:
' - on with DiRT 3's default ip="dbox", and D-BOX's software on this PC (DboxInstalled): no engine or braking rumble,
'   and the file stays as it is. ip="dbox" is not an address: dirt3_game.exe then loads D-BOX's LiveMotion plug-in
'   (Program Files\D-BOX\Gaming\LiveMotion\dbox_grid) and drives a D-BOX motion rig through it, without UDP. 0.1.33
'   replaced it for VR sessions, and a player's rig stopped moving in launcher sessions (4 Dec 2026).
' - off, or ip="dbox" without D-BOX's software: session. A VR session's graphics file turns it on to 127.0.0.1:SessionPort with
'   extradata 3, one packet per frame (StageMotion, an approved part of the graphics transform); the renderer keeps the
'   packets on this PC. Restored with the rest of the file after the session.
' - on to a real address with extradata 3: own. The file stays as it is; the renderer reads each packet on that port
'   and passes it on (SimHub and the like keep working).
' - on to a real address with less extradata, or no single <motion> element: no engine or braking rumble; the session
'   log says why.
' A desktop session has no graphics file transform, so there engine and braking rumble need the player's own telemetry.
Public Module RumbleLaunch
    ' Free and fixed, and not 20777, the usual SimHub / D-BOX port (GRID Autosport VR's).
    Public Const SessionPort As Integer = 20799
    Public Const StrengthVariable As String = "DIRT3VR_RUMBLE"
    Public Const TelemetryVariable As String = "DIRT3VR_RUMBLE_FX"
    ' The session's <motion>: on, to 127.0.0.1:SessionPort, one packet per frame (delay 1), extradata 3.
    Public ReadOnly SessionMotion As (Name As String, Value As String)() = {("enabled", "true"), ("ip", "127.0.0.1"), ("port", SessionPort.ToString(Globalization.CultureInfo.InvariantCulture)), ("delay", "1"), ("extradata", "3")}

    ' Where engine and braking rumble get the telemetry: Mode "session" or "own" with its port, or "" with a Note.
    Public Class TelemetryPlan
        Public Property Mode As String = ""
        Public Property Port As Integer
        Public Property Note As String = ""
        Public ReadOnly Property Staged As Boolean
            Get
                Return Mode = "session"
            End Get
        End Property
    End Class

    ' Whether rumble needs the renderer: a strength other than the game's, or engine or braking rumble.
    Public Function Wanted(settings As LauncherSettings) As Boolean
        Return settings.RumbleStrength <> 100 OrElse Effects(settings)
    End Function

    Public Function Effects(settings As LauncherSettings) As Boolean
        Return settings.RumbleEngine > 0 OrElse settings.RumbleBraking > 0
    End Function

    ' The player's graphics file, or Nothing when it's missing or unreadable.
    Public Function ReadGraphics(context As InstallContext) As Byte()
        Try
            SafeFiles.NoLinks(context.GraphicsPath)
            Return If(File.Exists(context.GraphicsPath), File.ReadAllBytes(context.GraphicsPath), Nothing)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Return Nothing
        End Try
    End Function

    Private Function ReadRoot(data As Byte()) As XElement
        If data Is Nothing OrElse data.Length > 10 * 1024 * 1024 Then Return Nothing
        Dim options As New XmlReaderSettings With {.DtdProcessing = DtdProcessing.Prohibit, .XmlResolver = Nothing, .MaxCharactersInDocument = 10 * 1024 * 1024}
        Try
            Using stream As New MemoryStream(data), reader = XmlReader.Create(stream, options)
                Dim root = XDocument.Load(reader).Root
                Return If(root IsNot Nothing AndAlso root.Name = "hardware_settings_config", root, Nothing)
            End Using
        Catch ex As XmlException
            Return Nothing
        End Try
    End Function

    ' sessionAllowed: whether this session can turn the telemetry on (a VR session's graphics file); without it, only
    ' the player's own extradata 3 telemetry is used. dboxInstalled: for tests; Nothing looks for D-BOX's software on
    ' this PC (DboxInstalled), only when the telemetry is on with ip="dbox".
    Public Function Plan(graphics As Byte(), settings As LauncherSettings, sessionAllowed As Boolean, Optional dboxInstalled As Boolean? = Nothing) As TelemetryPlan
        If Not Effects(settings) Then Return New TelemetryPlan
        Dim root = ReadRoot(graphics)
        Dim motions = If(root?.Elements("motion").ToArray(), Array.Empty(Of XElement)())
        If motions.Length <> 1 Then Return New TelemetryPlan With {.Note = "No engine or braking rumble: DiRT 3's graphics settings file has no single <motion> element for its telemetry."}
        Dim motion = motions(0)
        Dim enabled = String.Equals(motion.Attribute("enabled")?.Value, "true", StringComparison.OrdinalIgnoreCase)
        Dim ip = If(motion.Attribute("ip")?.Value, "").Trim()
        Dim dbox = String.Equals(ip, "dbox", StringComparison.OrdinalIgnoreCase)
        If enabled AndAlso dbox AndAlso If(dboxInstalled, RumbleLaunch.DboxInstalled()) Then
            Return New TelemetryPlan With {.Note = "No engine or braking rumble: DiRT 3's motion output goes to D-BOX (ip=""dbox"" with D-BOX's software on this PC), and is left as it is."}
        End If
        If Not enabled OrElse ip = "" OrElse dbox Then
            If sessionAllowed Then Return New TelemetryPlan With {.Mode = "session", .Port = SessionPort}
            Return New TelemetryPlan With {.Note = "No engine or braking rumble on the monitor: they need DiRT 3's motion telemetry, which only Launch VR turns on for the session. With your own UDP telemetry on, extradata 3, they work here too."}
        End If
        Dim port, extra As Integer
        Dim portValid = Integer.TryParse(motion.Attribute("port")?.Value, Globalization.NumberStyles.None, Globalization.CultureInfo.InvariantCulture, port) AndAlso port >= 1 AndAlso port <= 65535
        Dim extraValid = Integer.TryParse(motion.Attribute("extradata")?.Value, Globalization.NumberStyles.None, Globalization.CultureInfo.InvariantCulture, extra)
        If Not portValid Then Return New TelemetryPlan With {.Note = "No engine or braking rumble: your own motion telemetry has no valid port."}
        If Not extraValid OrElse extra < 3 Then Return New TelemetryPlan With {.Note = "No engine or braking rumble: your own motion telemetry (" & ip & ":" & port.ToString(Globalization.CultureInfo.InvariantCulture) & ") sends extradata " & If(motion.Attribute("extradata")?.Value, "0") & "; they need extradata 3. Your telemetry setting is left as it is."}
        Return New TelemetryPlan With {.Mode = "own", .Port = port}
    End Function

    ' D-BOX's software on this PC: its folder under either Program Files (DiRT 3 looks for D-BOX\Gaming\LiveMotion
    ' there), or HKLM\SOFTWARE\D-BOX in the 32- or 64-bit registry view.
    Public Function DboxInstalled() As Boolean
        Dim roots = {Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetEnvironmentVariable("ProgramW6432")}
        For Each folder In roots
            If Not String.IsNullOrEmpty(folder) AndAlso Directory.Exists(Path.Combine(folder, "D-BOX")) Then Return True
        Next
        Try
            For Each view In {Microsoft.Win32.RegistryView.Registry32, Microsoft.Win32.RegistryView.Registry64}
                Using machine = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, view), key = machine.OpenSubKey("SOFTWARE\D-BOX")
                    If key IsNot Nothing Then Return True
                End Using
            Next
        Catch ex As Exception When TypeOf ex Is System.Security.SecurityException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is IOException
        End Try
        Return False
    End Function

    ' DIRT3VR_RUMBLE and DIRT3VR_RUMBLE_FX for the renderer: only what differs from off.
    Public Sub Configure(start As ProcessStartInfo, settings As LauncherSettings, telemetry As TelemetryPlan)
        start.Environment.Remove(StrengthVariable) : start.Environment.Remove(TelemetryVariable)
        If settings.RumbleStrength <> 100 Then start.Environment(StrengthVariable) = settings.RumbleStrength.ToString(Globalization.CultureInfo.InvariantCulture)
        If Effects(settings) AndAlso telemetry IsNot Nothing AndAlso telemetry.Mode <> "" Then
            start.Environment(TelemetryVariable) = String.Format(Globalization.CultureInfo.InvariantCulture, "{0},{1},{2},{3}", settings.RumbleEngine, settings.RumbleBraking, telemetry.Port, telemetry.Mode)
        End If
    End Sub

    ' For session.json: the choices and where the telemetry came from.
    Public Function Summary(settings As LauncherSettings, telemetry As TelemetryPlan) As String
        Dim source = If(Not Effects(settings), "off", If(telemetry Is Nothing OrElse telemetry.Mode = "", "none", telemetry.Mode & " port " & telemetry.Port.ToString(Globalization.CultureInfo.InvariantCulture)))
        Return String.Format(Globalization.CultureInfo.InvariantCulture, "strength {0}%, engine {1}%, braking {2}%, telemetry {3}", settings.RumbleStrength, settings.RumbleEngine, settings.RumbleBraking, source)
    End Function

    ' The session's telemetry in a graphics file's root (ExperimentalFiles.Graphics): the single <motion> element gets
    ' SessionMotion. Refused without exactly one.
    Public Sub StageMotion(root As XElement)
        Dim motions = root.Elements("motion").ToArray()
        If motions.Length <> 1 Then Throw New IOException("Unexpected motion telemetry settings structure.")
        For Each item In SessionMotion
            motions(0).SetAttributeValue(item.Name, item.Value)
        Next
    End Sub

    ' The session-owned telemetry attributes, for comparing a game rewrite (ExperimentalFiles.OnlySessionValuesChanged).
    Public Sub RemoveMotion(root As XElement)
        For Each motion In root.Elements("motion")
            For Each item In SessionMotion
                motion.Attribute(item.Name)?.Remove()
            Next
        Next
    End Sub

    ' Puts back the original's telemetry attributes (ExperimentalFiles.RestoreSessionValues); one the original lacks is
    ' removed. False without exactly one <motion> in each.
    Public Function RestoreMotion(target As XElement, original As XElement) As Boolean
        Dim current = target.Elements("motion").ToArray(), source = original.Elements("motion").ToArray()
        If current.Length <> 1 OrElse source.Length <> 1 Then Return False
        For Each item In SessionMotion
            Dim value = source(0).Attribute(item.Name)
            If value Is Nothing Then current(0).Attribute(item.Name)?.Remove() Else current(0).SetAttributeValue(item.Name, value.Value)
        Next
        Return True
    End Function
End Module
