Imports Xunit

Public Class UpdaterTests
    <Fact>
    Public Sub ChecksumLookup()
        Dim sums = "aaaa" & New String("0"c, 60) & "  Nipsis-win-x64.zip" & vbCrLf &
                   "bbbb" & New String("1"c, 60) & " *Nipsis-Setup-1.0.0.exe" & vbLf
        Assert.Equal("aaaa" & New String("0"c, 60), Updater.HashFromSums(sums, "nipsis-win-x64.zip"))
        Assert.Equal("bbbb" & New String("1"c, 60), Updater.HashFromSums(sums, "Nipsis-Setup-1.0.0.exe"))
        Assert.Equal("", Updater.HashFromSums(sums, "other.exe"))
    End Sub

    <Fact>
    Public Sub ChangelogSectionOfOneVersion()
        Dim text = "# Changelog" & vbLf & "## 1.1.0" & vbLf & "- New" & vbLf & "## 1.0.0" & vbLf & "- First"
        Assert.Equal("- New", Updater.ChangelogSection(text, New Version(1, 1, 0, 0)))
        Assert.Equal("- First", Updater.ChangelogSection(text, New Version(1, 0, 0, 0)))
    End Sub

    <Fact>
    Public Sub ReleaseNotesAreSimplified()
        Dim notes = Updater.SimpleNotes("- **Faster** cleaning" & vbLf & "---" & vbLf & "**Download:** Nipsis-win-x64.zip")
        Assert.Equal(ChrW(&H2022) & " Faster cleaning", notes)
    End Sub

    <Fact>
    Public Sub WebReleaseUsesNipsisFileNames()
        Dim info = Updater.WebRelease("1.2.3")
        Assert.Equal("Nipsis-Setup-1.2.3.exe", info.InstallerName)
        Assert.Equal("Nipsis-win-x64.zip", info.ZipName)
        Assert.StartsWith("https://github.com/polemarxos/Nipsis/releases/download/1.2.3/", info.SumsUrl)
    End Sub
End Class
