Imports System.IO

' Direct practice starts in the view last chosen with Change View (#cfa9482d). DiRT 3 keeps that view in the player's
' profile, which a direct start doesn't load, so the renderer writes the view's name to a small file whenever the player
' changes it (DIRT3VR_VIEW_FILE) and starts the next direct session with it (DIRT3VR_START_VIEW). The monitor and VR each
' have their own. VR starts in the cockpit until a view was chosen; the monitor in DiRT 3's own chase view.
Public NotInheritable Class StartViews
    Public Const Cockpit As String = "head-cam"
    ' The five views Change View goes through, by their names in every car's cameras.xml.
    Public Shared ReadOnly Names As IReadOnlyList(Of String) = {"chase_close", "chase_far", "bumper", "bonnet", Cockpit}
    Private Const FileVariable As String = "DIRT3VR_VIEW_FILE"
    Private Const StartVariable As String = "DIRT3VR_START_VIEW"

    Private Sub New()
    End Sub

    Public Shared Function PathFor(context As InstallContext, vr As Boolean) As String
        Return Path.Combine(context.UserRoot, If(vr, "last-view-vr.txt", "last-view-monitor.txt"))
    End Function

    ' The view last chosen; "" without one, or when the file can't be read or holds anything else.
    Public Shared Function Last(context As InstallContext, vr As Boolean) As String
        Dim file = PathFor(context, vr)
        Try
            SafeFiles.NoLinks(file)
            Dim info As New FileInfo(file)
            If Not info.Exists OrElse info.Length > 32 Then Return ""
            Dim name = IO.File.ReadAllText(file).Trim()
            Return If(Names.Contains(name), name, "")
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Return ""
        End Try
    End Function

    ' The view a direct start begins in; "" leaves it to DiRT 3, or to Start races in the cockpit view (Launch VR).
    Public Shared Function ForLaunch(context As InstallContext, settings As LauncherSettings, vr As Boolean) As String
        If settings.LaunchMode <> "direct" OrElse (vr AndAlso settings.StartInCockpit) Then Return ""
        Dim view = Last(context, vr)
        Return If(view = "" AndAlso vr, Cockpit, view)
    End Function

    ' Every session with the renderer remembers the view, so a choice in a Normal launch counts too.
    Public Shared Sub Configure(start As ProcessStartInfo, context As InstallContext, settings As LauncherSettings, vr As Boolean)
        start.Environment(FileVariable) = PathFor(context, vr)
        Dim view = ForLaunch(context, settings, vr)
        If view = "" Then start.Environment.Remove(StartVariable) Else start.Environment(StartVariable) = view
    End Sub
End Class
