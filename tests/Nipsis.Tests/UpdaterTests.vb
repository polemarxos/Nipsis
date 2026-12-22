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
    <Fact>
    Public Sub ReplacesTheExeAndKeepsTheOldOne()
        Using d As New TestDir()
            Dim cur = d.File("app/Nipsis.exe", "old version")
            Dim newExe = d.File("update/Nipsis.new.exe", "new version")
            Dim prepared As New PreparedUpdate With {.Info = New UpdateInfo With {.Version = New Version(9, 9, 9)}, .FilePath = newExe,
                                                     .FileSha256 = Updater.Sha256File(newExe), .Verified = True}
            Updater.ReplaceRunningExe(prepared, cur)
            Assert.Equal("new version", IO.File.ReadAllText(cur))
            Dim old = IO.Path.Combine(IO.Path.GetDirectoryName(cur), "Nipsis.old.exe")
            Assert.Equal("old version", IO.File.ReadAllText(old))
            ' a second update while the first old file is still there
            Dim newer = d.File("update2/Nipsis.new.exe", "newer version")
            Updater.ReplaceRunningExe(New PreparedUpdate With {.Info = prepared.Info, .FilePath = newer, .FileSha256 = Updater.Sha256File(newer)}, cur)
            Assert.Equal("newer version", IO.File.ReadAllText(cur))
            Updater.CleanupOldExe(IO.Path.GetDirectoryName(cur))
            Assert.False(IO.File.Exists(old))
            Assert.True(IO.File.Exists(cur))
        End Using
    End Sub

    <Fact>
    Public Sub AChangedDownloadChangesNothing()
        Using d As New TestDir()
            Dim cur = d.File("app/Nipsis.exe", "old version")
            Dim newExe = d.File("update/Nipsis.new.exe", "new version")
            Dim prepared As New PreparedUpdate With {.Info = New UpdateInfo With {.Version = New Version(9, 9, 9)}, .FilePath = newExe,
                                                     .FileSha256 = Updater.Sha256File(newExe)}
            IO.File.WriteAllText(newExe, "tampered")
            Assert.ThrowsAny(Of Exception)(Sub() Updater.ReplaceRunningExe(prepared, cur))
            Assert.Equal("old version", IO.File.ReadAllText(cur))
            Assert.False(IO.File.Exists(IO.Path.Combine(IO.Path.GetDirectoryName(cur), "Nipsis.old.exe")))
        End Using
    End Sub
    <Fact>
    Public Sub ExtractsTheExeFromTheZipInMemory()
        Using d As New TestDir()
            Dim ms As New IO.MemoryStream()
            Using z As New IO.Compression.ZipArchive(ms, IO.Compression.ZipArchiveMode.Create, True)
                Using w As New IO.StreamWriter(z.CreateEntry("Nipsis.exe").Open())
                    w.Write("the exe")
                End Using
            End Using
            Dim dest = IO.Path.Combine(d.Path, "Nipsis.new.exe")
            Updater.ExtractExe(ms.ToArray(), dest)
            Assert.Equal("the exe", IO.File.ReadAllText(dest))
            Updater.CleanupOldExe(d.Path)
            Assert.False(IO.File.Exists(dest))
        End Using
    End Sub
End Class
