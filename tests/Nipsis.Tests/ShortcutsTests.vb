Imports System.Collections.Generic
Imports System.IO
Imports System.Text
Imports Xunit

Public Class ShortcutsTests

    ''' <summary>A minimal .lnk with a LinkInfo block (local path, drive type) and optional arguments.</summary>
    Private Shared Function MakeLnk(target As String, Optional driveType As Integer = 3, Optional args As String = "", Optional network As Boolean = False,
                                    Optional ansi As Encoding = Nothing, Optional relative As String = "") As Byte()
        Dim ms As New MemoryStream()
        Dim w As New BinaryWriter(ms)
        Dim flags As UInteger = &H2UI Or &H80UI
        If args <> "" Then flags = flags Or &H20UI
        If relative <> "" Then flags = flags Or &H8UI
        w.Write(&H4CUI)
        w.Write(New Byte(15) {})
        w.Write(flags)
        w.Write(New Byte(76 - 24 - 1) {})
        ' LinkInfo: header 0x1C, VolumeID right after, then the ANSI path
        Dim pathBytes = If(ansi, Encoding.Latin1).GetBytes(target & ChrW(0))
        Dim volume As Byte() = New Byte(16) {}
        BitConverter.GetBytes(17UI).CopyTo(volume, 0)
        BitConverter.GetBytes(CUInt(driveType)).CopyTo(volume, 4)
        BitConverter.GetBytes(16UI).CopyTo(volume, 12)
        Dim headerSize As Integer = &H1C
        Dim size As Integer = headerSize + volume.Length + pathBytes.Length + 1
        w.Write(CUInt(size))
        w.Write(CUInt(headerSize))
        w.Write(If(network, 3UI, 1UI))
        w.Write(CUInt(headerSize))                              ' VolumeIDOffset
        w.Write(CUInt(headerSize + volume.Length))              ' LocalBasePathOffset
        w.Write(0UI)                                            ' CommonNetworkRelativeLinkOffset
        w.Write(CUInt(size - 1))                                ' CommonPathSuffixOffset (empty string)
        w.Write(volume)
        w.Write(pathBytes)
        w.Write(CByte(0))
        If relative <> "" Then
            w.Write(CUShort(relative.Length))
            w.Write(Encoding.Unicode.GetBytes(relative))
        End If
        If args <> "" Then
            w.Write(CUShort(args.Length))
            w.Write(Encoding.Unicode.GetBytes(args))
        End If
        w.Write(0UI)                                            ' end of extra data
        Return ms.ToArray()
    End Function

    <Fact>
    Public Sub ReadsTargetAndArguments()
        Dim info = ShortcutsCore.ReadLnk(MakeLnk("C:\Program Files\App\app.exe", 3, "--fast"))
        Assert.NotNull(info)
        Assert.Equal("C:\Program Files\App\app.exe", info.TargetPath)
        Assert.Equal("--fast", info.Arguments)
        Assert.Equal(3, info.DriveType)
    End Sub

    ''' <summary>Shortcuts into folders with Greek names (Windows writes the path in code page 1253).</summary>
    <Fact>
    Public Sub GreekFolderNamesAreReadCorrectly()
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance)
        Dim greek = Encoding.GetEncoding(1253)
        ShortcutsCore.AnsiCodePage = 1253
        Try
            Using d As New TestDir()
                Dim exe = d.File("ΠΡΟΓΡΑΜΜΑΤΑ/Σύστημα/app.exe", "x")
                Dim info = ShortcutsCore.ReadLnk(MakeLnk(exe, 3, "", False, greek))
                Assert.Equal(exe, info.TargetPath)
                Assert.True(info.TargetFromAnsi)
                Assert.False(ShortcutsCore.IsBroken(info))
                ' and a Greek path that is really gone is still found
                Dim gone = Path.Combine(d.Path, "ΠΡΟΓΡΑΜΜΑΤΑ", "άλλο.exe")
                Assert.True(ShortcutsCore.IsBroken(ShortcutsCore.ReadLnk(MakeLnk(gone, 3, "", False, greek))))
            End Using
        Finally
            ShortcutsCore.AnsiCodePage = 0
        End Try
    End Sub

    <Fact>
    Public Sub UnknownLettersAreNeverReported()
        Using d As New TestDir()
            Dim info As New LnkInfo With {.TargetPath = Path.Combine(d.Path, "???", "app.exe"), .TargetFromAnsi = True}
            Assert.False(ShortcutsCore.IsBroken(info))
        End Using
    End Sub

    <Fact>
    Public Sub RelativePathKeepsAShortcutAlive()
        Using d As New TestDir()
            d.File("Apps/Τεστ/app.exe", "x")
            Dim link = Path.Combine(d.Path, "Links", "app.lnk")
            Directory.CreateDirectory(Path.GetDirectoryName(link))
            ' the stored absolute path is wrong (e.g. written with another code page), the Unicode relative one is right
            Dim rel = Path.Combine("..", "Apps", "Τεστ", "app.exe")
            Dim info = ShortcutsCore.ReadLnk(MakeLnk(Path.Combine(d.Path, "Apps", "Ôåóô", "app.exe"), 3, "", False, Nothing, rel))
            Assert.Equal(rel, info.RelativePath)
            Assert.True(ShortcutsCore.IsBroken(info))
            Assert.False(ShortcutsCore.IsBroken(info, link))
        End Using
    End Sub

    <Fact>
    Public Sub NotAShortcut()
        Assert.Null(ShortcutsCore.ReadLnk(Encoding.ASCII.GetBytes("hello")))
        Assert.Null(ShortcutsCore.ReadLnk(New Byte(200) {}))
    End Sub

    <Fact>
    Public Sub BrokenOnlyWhenSurelyMissing()
        Using d As New TestDir()
            Dim existing = d.File("app.exe", "x")
            Dim missing = Path.Combine(d.Path, "gone.exe")
            Assert.False(ShortcutsCore.IsBroken(ShortcutsCore.ReadLnk(MakeLnk(existing))))
            Assert.True(ShortcutsCore.IsBroken(ShortcutsCore.ReadLnk(MakeLnk(missing))))
            ' removable drives, network places and installer shortcuts are never reported
            Assert.False(ShortcutsCore.IsBroken(ShortcutsCore.ReadLnk(MakeLnk(missing, 2))))
            Assert.False(ShortcutsCore.IsBroken(ShortcutsCore.ReadLnk(MakeLnk(missing, 4, "", True))))
            ' a folder of this PC that is also shared on the network is still local
            Assert.True(ShortcutsCore.IsBroken(ShortcutsCore.ReadLnk(MakeLnk(missing, 3, "", True))))
            Assert.False(ShortcutsCore.IsBroken(New LnkInfo With {.TargetPath = missing, .IsAdvertised = True}))
            Assert.False(ShortcutsCore.IsBroken(New LnkInfo With {.TargetPath = ""}))
        End Using
    End Sub

    <Fact>
    Public Sub FindsBrokenShortcutsInAFolder()
        Using d As New TestDir()
            d.Bytes("Desktop/ok.lnk", MakeLnk(d.File("ok.exe", "x")))
            d.Bytes("Desktop/sub/broken.lnk", MakeLnk(Path.Combine(d.Path, "nothing.exe")))
            Dim found = ShortcutsCore.FindBroken({New KeyValuePair(Of String, String)(Path.Combine(d.Path, "Desktop"), "Desktop")}.ToList())
            Assert.Single(found)
            Assert.EndsWith("broken.lnk", found(0).LinkPath)
        End Using
    End Sub
    Private Shared Function FileItem(name As String, isFolder As Boolean) As Byte()
        Dim body As New List(Of Byte)
        body.Add(CByte(If(isFolder, &H31, &H32)))     ' type
        body.Add(0)                                    ' unknown
        body.AddRange(BitConverter.GetBytes(0))        ' size
        body.AddRange(BitConverter.GetBytes(0))        ' date
        body.AddRange(BitConverter.GetBytes(CShort(0))) ' attributes
        Dim shortName = System.Text.Encoding.ASCII.GetBytes(name.ToUpperInvariant().Substring(0, Math.Min(8, name.Length)) & Chr(0))
        body.AddRange(shortName)
        If body.Count Mod 2 = 1 Then body.Add(0)
        Dim longName = System.Text.Encoding.Unicode.GetBytes(name & Chr(0))
        Dim block As New List(Of Byte)
        block.AddRange(BitConverter.GetBytes(CUShort(46 + longName.Length + 2)))
        block.AddRange(BitConverter.GetBytes(CUShort(9)))
        block.AddRange(BitConverter.GetBytes(&HBEEF0004UI))
        block.AddRange(New Byte(46 - 8 - 1) {})
        block.AddRange(longName)
        block.AddRange(New Byte(1) {})
        body.AddRange(block)
        Dim item As New List(Of Byte)
        item.AddRange(BitConverter.GetBytes(CUShort(body.Count + 2)))
        item.AddRange(body)
        Return item.ToArray()
    End Function

    <Fact>
    Public Sub TargetFromItemListWhenThereIsNoLinkInfo()
        Dim items As New List(Of Byte)
        Dim root As New List(Of Byte) From {&H14, 0, &H1F, &H50}
        root.AddRange(New Byte(15) {})
        items.AddRange(root)
        Dim drive As New List(Of Byte)
        drive.AddRange(BitConverter.GetBytes(CUShort(25)))
        drive.Add(&H2F)
        drive.AddRange(System.Text.Encoding.ASCII.GetBytes("C:\"))
        drive.AddRange(New Byte(25 - 3 - 3 - 1) {})
        items.AddRange(drive)
        items.AddRange(FileItem("Program Files", True))
        items.AddRange(FileItem("HandBrake", True))
        items.AddRange(FileItem("uninst.exe", False))
        items.AddRange(New Byte() {0, 0})
        Dim data As New List(Of Byte)
        Dim header(75) As Byte
        BitConverter.GetBytes(&H4CUI).CopyTo(header, 0)
        BitConverter.GetBytes(&H1UI Or &H80UI).CopyTo(header, &H14)
        data.AddRange(header)
        data.AddRange(BitConverter.GetBytes(CUShort(items.Count)))
        data.AddRange(items)
        data.AddRange(New Byte(3) {})
        Dim info = ShortcutsCore.ReadLnk(data.ToArray())
        Assert.NotNull(info)
        Assert.True(info.FromIdList)
        Assert.StartsWith("C:", info.TargetPath)
        Assert.Contains("Program Files", info.TargetPath)
        Assert.Contains("HandBrake", info.TargetPath)
        Assert.EndsWith("uninst.exe", info.TargetPath)
    End Sub
End Class
