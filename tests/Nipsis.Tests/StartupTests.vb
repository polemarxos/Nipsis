Imports Xunit

Public Class StartupTests
    <Theory>
    <InlineData("""C:\Program Files\App\app.exe"" --min", "C:\Program Files\App\app.exe")>
    <InlineData("C:\Program Files\App\app.exe --min", "C:\Program Files\App\app.exe")>
    <InlineData("C:\Tools\tool.exe", "C:\Tools\tool.exe")>
    <InlineData("rundll32.exe shell32.dll,Control_RunDLL", "rundll32.exe")>
    <InlineData("C:\Scripts\start me.bat /q", "C:\Scripts\start me.bat")>
    <InlineData("""C:\Odd path\no end", "C:\Odd path\no end")>
    <InlineData("", "")>
    Public Sub FindsTheProgramInACommand(cmd As String, expected As String)
        Assert.Equal(expected, StartupCore.ParseCommandPath(cmd))
    End Sub

    <Fact>
    Public Sub ServiceStartTypes()
        Assert.Equal("auto", StartupCore.StartTypeName(2, False))
        Assert.Equal("delayed-auto", StartupCore.StartTypeName(2, True))
        Assert.Equal("demand", StartupCore.StartTypeName(3, False))
        Assert.Equal("disabled", StartupCore.StartTypeName(4, False))
    End Sub

    <Fact>
    Public Sub ApprovedValuesLikeTaskManager()
        Dim off = StartupCore.MakeApprovedValue(False, New DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc))
        Dim on_ = StartupCore.MakeApprovedValue(True)
        Assert.Equal(12, off.Length)
        Assert.Equal(3, off(0))
        Assert.Equal(2, on_(0))
        Assert.True(StartupCore.IsDisabledValue(off))
        Assert.False(StartupCore.IsDisabledValue(on_))
        Assert.False(StartupCore.IsDisabledValue(Nothing))
        Assert.True(StartupCore.IsDisabledValue(New Byte() {7, 0, 0, 0}))        ' any odd value means off
        Assert.Equal(New DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc).ToFileTimeUtc(), BitConverter.ToInt64(off, 4))
    End Sub
End Class
