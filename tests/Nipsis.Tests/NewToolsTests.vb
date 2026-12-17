Imports System.Collections.Generic
Imports System.Linq
Imports System.IO
Imports System.Text
Imports Xunit

Public Class WingetErrorTests
    <Fact>
    Public Sub KnownCodesHavePlainWords()
        Assert.Contains("different way", WingetErrors.Describe(-1978335090))      ' 0x8A15008E, seen on VirtualDesktop.Streamer
        Assert.Contains("running", WingetErrors.Describe(&H8A150101))
        Assert.Equal("", WingetErrors.Describe(0))
        Assert.Equal("", WingetErrors.Describe(12345))
    End Sub

    <Fact>
    Public Sub EveryMessageIsTranslated()
        Dim greek = Lang.GreekTable()
        For Each t In WingetErrors.AllTexts()
            Assert.True(greek.ContainsKey(t), "Missing Greek: " & t)
        Next
    End Sub
End Class

Public Class RepairTests
    Private Shared Function Decode(bytes As Byte(), Optional chunk As Integer = 7) As List(Of String)
        Dim lines As New List(Of String)
        Dim d As New RepairCore.OutputDecoder(Encoding.ASCII, Sub(l) lines.Add(l))
        For i As Integer = 0 To bytes.Length - 1 Step chunk
            Dim n = Math.Min(chunk, bytes.Length - i)
            d.Feed(bytes.Skip(i).Take(n).ToArray(), n)
        Next
        d.Flush()
        Return lines
    End Function

    <Fact>
    Public Sub SfcStyleUtf16OutputIsRead()
        Dim lines = Decode(Encoding.Unicode.GetBytes("Beginning system scan." & vbCrLf & "Verification 45% complete." & vbCr & "Verification 100% complete." & vbCrLf))
        Assert.Equal({"Beginning system scan.", "Verification 45% complete.", "Verification 100% complete."}, lines.ToArray())
    End Sub

    <Fact>
    Public Sub DismStyleOutputIsRead()
        Dim lines = Decode(Encoding.ASCII.GetBytes("Deployment Image Servicing and Management tool" & vbCrLf & "[==  10.0%  ]" & vbCr & "[====100.0%====]" & vbCrLf & "The operation completed successfully." & vbCrLf))
        Assert.Equal(4, lines.Count)
        Assert.Equal("The operation completed successfully.", lines(3))
    End Sub

    <Fact>
    Public Sub TasksAndResults()
        Dim tasks = RepairCore.Tasks()
        Assert.Equal(tasks.Count, tasks.Select(Function(t) t.Id).Distinct().Count())
        Assert.Contains(tasks, Function(t) t.Id = "sfc" AndAlso t.Args = "/scannow")
        Assert.DoesNotContain(tasks, Function(t) t.Args.Contains("ResetBase", StringComparison.OrdinalIgnoreCase))
        Assert.Contains("restart", RepairCore.DescribeExit("chkdsk", 3))
        Assert.Contains("internet", RepairCore.DescribeExit("dism_restore", -2146498529))
        Dim greek = Lang.GreekTable()
        For Each t In tasks
            Assert.True(greek.ContainsKey(t.Name), "Missing Greek: " & t.Name)
            Assert.True(greek.ContainsKey(t.Description), "Missing Greek: " & t.Description)
        Next
    End Sub
End Class

Public Class DriveHealthTests
    <Fact>
    Public Sub NvmeHealthLog()
        Dim log(511) As Byte
        log(0) = 0
        BitConverter.GetBytes(CUShort(273 + 41)).CopyTo(log, 1)   ' 41 °C
        log(3) = 100                                                ' spare
        log(5) = 7                                                  ' 7 % used
        BitConverter.GetBytes(20000000UL).CopyTo(log, 48)           ' data units written (x 512,000 bytes)
        BitConverter.GetBytes(4321UL).CopyTo(log, 128)              ' hours
        BitConverter.GetBytes(2UL).CopyTo(log, 160)                 ' media errors
        Dim d As New DriveHealth With {.Model = "Test NVMe", .Errors = 1}
        DriveHealthCore.ApplyNvmeLog(d, log)
        Assert.Equal(41, d.TemperatureC)
        Assert.Equal(7, d.LifeUsedPercent)
        Assert.Equal(20000000L * 512000, d.BytesWritten)
        Assert.Equal(4321L, d.PowerOnHours)
        Assert.Equal(2L, d.Errors)
        Assert.Empty(d.Notes)
    End Sub

    Private Shared Sub PutAttr(sector As Byte(), slot As Integer, id As Integer, current As Integer, raw As Long)
        Dim o = 2 + slot * 12
        sector(o) = CByte(id)
        sector(o + 3) = CByte(current)
        sector(o + 4) = CByte(current)
        For b = 0 To 5
            sector(o + 5 + b) = CByte((raw >> (8 * b)) And &HFF)
        Next
    End Sub

    <Fact>
    Public Sub SamsungUncorrectableErrorsAreCounted()
        Dim s(511) As Byte
        PutAttr(s, 0, 5, 100, 0)
        PutAttr(s, 1, 187, 99, 8823)        ' Samsung Magician: Uncorrectable Error Count
        PutAttr(s, 2, 195, 199, 8823)       ' ECC error rate: the same count again, not added
        PutAttr(s, 3, 199, 100, 4)          ' cable errors: not drive errors
        PutAttr(s, 4, 190, 78, 22)          ' Samsung reports temperature as "airflow temperature"
        PutAttr(s, 5, 177, 97, 40)
        Dim d As New DriveHealth With {.Model = "Samsung SSD 870 EVO 1TB", .Media = "SSD"}
        DriveHealthCore.ApplySmart(d, DriveHealthCore.ParseSmart(s))
        Assert.Equal(8823L, d.Errors)
        Assert.Equal(22, d.TemperatureC)
        Assert.Equal(97, d.LifeLeftPercent)
        Assert.Single(d.Notes)
    End Sub

    <Fact>
    Public Sub SataSmartAttributes()
        Dim s(511) As Byte
        PutAttr(s, 0, 9, 99, 12000)
        PutAttr(s, 1, 194, 70, 35)
        PutAttr(s, 2, 177, 92, 50)
        PutAttr(s, 3, 241, 99, 1000000000L)
        PutAttr(s, 4, 5, 100, 3)
        Dim attrs = DriveHealthCore.ParseSmart(s)
        Assert.Equal(5, attrs.Count)
        Dim d As New DriveHealth With {.Model = "Samsung SSD 870 EVO", .Media = "SSD"}
        DriveHealthCore.ApplySmart(d, attrs)
        Assert.Equal(12000L, d.PowerOnHours)
        Assert.Equal(35, d.TemperatureC)
        Assert.Equal(8, d.LifeUsedPercent)
        Assert.Equal(1000000000L * 512, d.BytesWritten)
        Assert.Equal(3L, d.Errors)
        Assert.NotEmpty(d.Notes)
        ' Intel counts in 32 MiB units
        Dim i As New DriveHealth With {.Model = "INTEL SSDSC2KW", .Media = "SSD"}
        DriveHealthCore.ApplySmart(i, attrs)
        Assert.Equal(1000000000L * 32 * 1024 * 1024, i.BytesWritten)
    End Sub

    <Fact>
    Public Sub WindowsAnswerOneOrMany()
        Dim one = DriveHealthCore.ParseWindowsJson("{""Number"":0,""Model"":""Samsung SSD 990 PRO 2TB"",""Media"":""SSD"",""Bus"":""NVMe"",""Size"":2000398934016,""Health"":""Healthy"",""Temp"":38,""Wear"":2,""Hours"":800}")
        Assert.Single(one)
        Assert.Equal("SSD", one(0).Media)
        Assert.Equal(38, one(0).TemperatureC)
        Assert.Equal(2, one(0).LifeUsedPercent)
        Dim many = DriveHealthCore.ParseWindowsJson("[{""Number"":1,""Model"":""WD HDD"",""Media"":""HDD"",""Bus"":""SATA"",""Health"":""Warning"",""Wear"":5},{""Number"":0,""Model"":""A"",""Media"":""Unspecified"",""Bus"":""USB""}]")
        Assert.Equal(2, many.Count)
        Assert.Equal(0, many(0).Number)
        Assert.Null(many(1).LifeUsedPercent)                 ' wear is not shown for hard disks
        Assert.Empty(DriveHealthCore.ParseWindowsJson(""))
    End Sub
End Class

Public Class UninstallTests
    <Theory>
    <InlineData("7-Zip 24.08 (x64)", "7-Zip")>
    <InlineData("Mozilla Firefox (x64 en-US)", "Mozilla Firefox")>
    <InlineData("Notepad++ (64-bit x64)", "Notepad++")>
    <InlineData("VLC media player", "VLC media player")>
    <InlineData("Python 3.12.4 (64-bit)", "Python")>
    Public Sub NamesWithoutVersions(name As String, expected As String)
        Assert.Equal(expected, UninstallCore.CleanName(name))
    End Sub

    <Fact>
    Public Sub InstallDates()
        Assert.Equal(New Date(2024, 1, 31), UninstallCore.ParseInstallDate("20240131").Value)
        Assert.Null(UninstallCore.ParseInstallDate("2024"))
        Assert.Null(UninstallCore.ParseInstallDate(Nothing))
    End Sub

    <Fact>
    Public Sub UninstallCommands()
        Dim msi = UninstallCore.UninstallCommand(New InstalledProgram With {.UninstallString = "MsiExec.exe /I{12345678-1234-1234-1234-1234567890AB}"})
        Assert.EndsWith("msiexec.exe", msi.Exe)
        Assert.Equal("/X{12345678-1234-1234-1234-1234567890AB}", msi.Args)
        Dim quoted = UninstallCore.UninstallCommand(New InstalledProgram With {.UninstallString = """C:\Program Files\App\unins000.exe"" /SILENT"})
        Assert.Equal("C:\Program Files\App\unins000.exe", quoted.Exe)
        Assert.Equal("/SILENT", quoted.Args)
        Dim plain = UninstallCore.UninstallCommand(New InstalledProgram With {.UninstallString = "C:\Program Files\App\uninstall.exe /S"})
        Assert.Equal("C:\Program Files\App\uninstall.exe", plain.Exe)
        Assert.Equal("/S", plain.Args)
    End Sub

    <Fact>
    Public Sub LeftoverFoldersAreCareful()
        Using d As New TestDir()
            Dim root1 = Path.Combine(d.Path, "ProgramFiles")
            Dim root2 = Path.Combine(d.Path, "AppData")
            d.File("ProgramFiles/Coolapp/left.dat", "12345")
            d.File("AppData/Cool Vendor/Coolapp/settings.ini", "x")
            d.File("AppData/Cool Vendor/OtherApp/settings.ini", "x")
            d.File("ProgramFiles/Shared/Coolapp/x.dll", "x")
            d.File("AppData/Microsoft/keep.txt", "x")
            Dim p As New InstalledProgram With {.Name = "Coolapp 2.0 (x64)", .Publisher = "Cool Vendor"}
            Dim other As New InstalledProgram With {.Name = "OtherApp", .InstallLocation = Path.Combine(root2, "Cool Vendor", "OtherApp")}
            Dim found = UninstallCore.FindLeftoverFolders(p, {root1, root2}, {p, other})
            Assert.Equal(2, found.Count)
            Assert.Contains(found, Function(f) f.Path.EndsWith(Path.Combine("ProgramFiles", "Coolapp")) AndAlso f.SizeBytes = 5)
            Assert.Contains(found, Function(f) f.Path.EndsWith(Path.Combine("Cool Vendor", "Coolapp")))
            ' the publisher folder itself is never offered: another program still lives in it
            Assert.DoesNotContain(found, Function(f) f.Path.EndsWith("Cool Vendor"))
        End Using
    End Sub

    <Fact>
    Public Sub SharedInstallFolderIsNotOffered()
        Using d As New TestDir()
            Dim lib_ = Path.Combine(d.Path, "Games")
            d.File("Games/SomeOtherGame/data.bin", "x")
            Dim p As New InstalledProgram With {.Name = "Coolgame", .InstallLocation = lib_}
            Assert.Empty(UninstallCore.FindLeftoverFolders(p, {Path.Combine(d.Path, "PF")}, {p}))
            Assert.True(UninstallCore.LooksLike("VLC", New InstalledProgram With {.Name = "VLC media player"}))
            Assert.True(UninstallCore.LooksLike("Notepad++", New InstalledProgram With {.Name = "Notepad++ (64-bit x64)"}))
            Assert.False(UninstallCore.LooksLike("Games", New InstalledProgram With {.Name = "Coolgame"}))
        End Using
    End Sub

    <Fact>
    Public Sub GeneralNamesAreNeverCandidates()
        Dim names = UninstallCore.NameCandidates(New InstalledProgram With {.Name = "Microsoft", .InstallLocation = "C:\Program Files\Common Files"})
        Assert.Empty(names)
    End Sub
End Class
