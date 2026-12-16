Imports Xunit

Public Class WingetTests
    Private Const English As String =
"   - " & vbCr & "   \ " & vbCr & "Name                          Id                        Version      Available    Source" & vbLf &
"-------------------------------------------------------------------------------------------------" & vbLf &
"Mozilla Firefox (x64 en-US)   Mozilla.Firefox           120.0        121.0        winget" & vbLf &
"7-Zip 23.01 (x64)             7zip.7zip                 23.01        24.07        winget" & vbLf &
"Some Very Long Program Name…  Vendor.VeryLongProgramId… 1.0          2.0          winget" & vbLf &
"3 upgrades available." & vbLf

    Private Const Greek As String =
"Όνομα          Αναγνωριστικό        Έκδοση  Διαθέσιμο  Προέλευση" & vbCrLf &
"----------------------------------------------------------------" & vbCrLf &
"Notepad++      Notepad++.Notepad++  8.6     8.7        winget" & vbCrLf &
"VLC            VideoLAN.VLC         3.0.20  3.0.21     winget" & vbCrLf &
"Ενημερώσεις: 2" & vbCrLf

    <Fact>
    Public Sub ReadsTheEnglishTable()
        Dim l = WingetCore.ParseUpgradeTable(English)
        Assert.Equal(3, l.Count)
        Assert.Equal("Mozilla Firefox (x64 en-US)", l(0).Name)
        Assert.Equal("Mozilla.Firefox", l(0).Id)
        Assert.Equal("120.0", l(0).Version)
        Assert.Equal("121.0", l(0).Available)
        Assert.Equal("winget", l(0).Source)
        Assert.False(l(1).IdTruncated)
        Assert.True(l(2).IdTruncated)
    End Sub

    <Fact>
    Public Sub ReadsATranslatedTable()
        Dim l = WingetCore.ParseUpgradeTable(Greek)
        Assert.Equal(2, l.Count)
        Assert.Equal("VideoLAN.VLC", l(1).Id)
        Assert.Equal("3.0.21", l(1).Available)
    End Sub

    <Fact>
    Public Sub NoTableNoUpdates()
        Assert.Empty(WingetCore.ParseUpgradeTable("No installed package found matching input criteria."))
        Assert.Empty(WingetCore.ParseUpgradeTable(""))
    End Sub

    <Fact>
    Public Sub IdsCannotBreakTheCommandLine()
        Assert.DoesNotContain("evil""", WingetCore.UpgradeArgs("evil"" --override x"))
    End Sub
End Class
