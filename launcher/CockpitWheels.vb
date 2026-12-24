Imports System.Globalization

' The cockpit steering wheel turns as far as the player's own (#c4357d34, as in GRID Autosport VR; src/wheel_rotation.h).
' DiRT 3 turns it by an animation up to a fixed angle at full lock. Hide driver turns it all the way and hides the driver
' (src/hide_driver.h, as Controls > Seat does); Follow keeps the driver and turns it with the real wheel, degree
' for degree, up to the animation's full lock. VR launches only.
Public NotInheritable Class CockpitWheels
    Public Const Game As String = "game", HideDriver As String = "hide-driver", Follow As String = "follow"
    Public Const DefaultRotation As Integer = 900
    Public Const EnvironmentName As String = "DIRT3VR_COCKPIT_WHEEL"
    Public Const HideDriverEnvironment As String = "DIRT3VR_HIDE_DRIVER"
    Public Shared ReadOnly Modes As String() = {Game, HideDriver, Follow}
    Public Shared ReadOnly Names As String() = {"Default (game)", "Hide driver", "Follow"}
    ' The renderer's smallest rotation (minimumDegrees).
    Private Const MinimumLaunchRotation As Integer = 10

    Private Sub New()
    End Sub

    Public Shared Function ValidRotation(degrees As Integer) As Boolean
        Return degrees >= DrivingControls.MinimumWheelRotation AndAlso degrees <= DrivingControls.MaximumWheelRotation
    End Function

    ' The share of the wheel's rotation in which DiRT 3 goes from full lock to full lock: the saturation of the steering
    ' it drives with. The launcher's bindings come first when this launch uses them (SessionActionMaps.ForLaunch), then the
    ' player's own DiRT 3 controls; without one wheel there, the whole rotation.
    Public Shared Function SteeringShare(launchMode As String, controls As DrivingControls, profile As ProfileControls) As Decimal
        If controls IsNot Nothing AndAlso controls.Enabled AndAlso (launchMode = "direct" OrElse controls.NormalLaunch) Then
            Dim bound = controls.SteeringWheel()
            If bound IsNot Nothing Then Return Share(bound.Max(Function(b) b.Saturation))
        End If
        If profile Is Nothing Then Return 1D
        Dim wheels = profile.Devices.Where(Function(device) device <> "keyboard" AndAlso device <> "xinput_pad" AndAlso
            profile.InputsFor("Steer Left", device).Any() AndAlso profile.InputsFor("Steer Right", device).Any()).ToArray()
        If wheels.Length <> 1 Then Return 1D
        Dim widest = profile.InputsFor("Steer Left", wheels(0)).Concat(profile.InputsFor("Steer Right", wheels(0))).Max(Function(input) input.Saturation)
        Return Share(Math.Round(CDec(widest), 4))
    End Function

    Private Shared Function Share(saturation As Decimal) As Decimal
        Return If(saturation > 0D AndAlso saturation < 1D, saturation, 1D)
    End Function

    ' What the renderer gets: "<degrees> full" or "<degrees> follow", or "" for the game's own wheel. With the driver
    ' hidden there are no hands to keep on the wheel, so Follow then turns it all the way too.
    Public Shared Function LaunchValue(settings As LauncherSettings, steeringShare As Decimal) As String
        If settings.CockpitWheel = Game Then Return ""
        Dim degrees = Math.Max(MinimumLaunchRotation, CInt(Math.Round(settings.CockpitWheelRotation * steeringShare)))
        Return degrees.ToString(CultureInfo.InvariantCulture) & If(settings.HidesDriver(), " full", " follow")
    End Function

    Public Shared Sub Configure(start As ProcessStartInfo, settings As LauncherSettings, steeringShare As Decimal)
        Dim value = LaunchValue(settings, steeringShare)
        If value = "" Then start.Environment.Remove(EnvironmentName) Else start.Environment(EnvironmentName) = value
        ' A race shows the driver whatever the camera file says, so the renderer hides the driver (src/hide_driver.h).
        If settings.HidesDriver() Then start.Environment(HideDriverEnvironment) = "1" Else start.Environment.Remove(HideDriverEnvironment)
    End Sub
End Class
