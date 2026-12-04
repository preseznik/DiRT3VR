Imports Microsoft.Win32

' DiRT 3's Steam library looks for Steam by the process id in HKCU\Software\Valve\Steam\ActiveProcess and
' quits at once, with exit code 1, when that process isn't running. Steam started from inside a packaged app
' (an agent's shell in the Claude app, for one) writes the id only into that app's own registry view, so a
' Steam that is open can still look closed to DiRT 3 and to this launcher. Exit code 1 alone says nothing.
Public Module SteamCheck
    Public Const NotFoundMessage As String = "DiRT 3 couldn't find Steam running, so it closed right away. Start Steam from the Start menu (if Steam is already open, exit it and start it again), then launch again."

    ' DiRT 3 looks for Steam before its window appears; a later exit with code 1 is something else.
    Public ReadOnly QuickExit As TimeSpan = TimeSpan.FromSeconds(30)

    ' Whether DiRT 3 would find Steam now: the registry entry and process check its Steam library makes.
    Public Function SteamFound() As Boolean
        Dim pid As Integer
        Try
            Using key = Registry.CurrentUser.OpenSubKey("Software\Valve\Steam\ActiveProcess")
                Dim value = key?.GetValue("pid")
                If TypeOf value Is Integer Then pid = CInt(value)
            End Using
        Catch ex As Exception When TypeOf ex Is Security.SecurityException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is IO.IOException
            Return True ' Unknown: say nothing rather than blame Steam.
        End Try
        Return ProcessAlive(pid)
    End Function

    Public Function ProcessAlive(pid As Integer) As Boolean
        If pid <= 0 Then Return False
        Try
            Using running = Process.GetProcessById(pid)
                Return Not running.HasExited
            End Using
        Catch ex As ArgumentException
            Return False
        Catch ex As InvalidOperationException
            Return False
        Catch ex As ComponentModel.Win32Exception
            Return True ' Running, but not ours to inspect.
        End Try
    End Function

    ' How long a finished game ran; MaxValue when Windows can't say.
    Public Function Lifetime(game As Process) As TimeSpan
        Try
            Return game.ExitTime - game.StartTime
        Catch ex As Exception When TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is ComponentModel.Win32Exception OrElse TypeOf ex Is NotSupportedException
            Return TimeSpan.MaxValue
        End Try
    End Function

    ' The Steam message for a DiRT 3 that quit with exit code 1 soon after it started while Steam can't be
    ' found; Nothing otherwise. findSteam replaces the real check in tests.
    Public Function ExitHint(exitCode As Integer?, ranFor As TimeSpan, Optional findSteam As Func(Of Boolean) = Nothing) As String
        If exitCode.GetValueOrDefault() <> 1 OrElse ranFor > QuickExit Then Return Nothing
        Dim found = If(findSteam IsNot Nothing, findSteam(), SteamFound())
        Return If(found, Nothing, NotFoundMessage)
    End Function
End Module
