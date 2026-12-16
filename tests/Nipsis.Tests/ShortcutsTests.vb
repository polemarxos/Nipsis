Imports System.IO
Imports System.Text
Imports Xunit

Public Class ShortcutsTests

    ''' <summary>A minimal .lnk with a LinkInfo block (local path, drive type) and optional arguments.</summary>
    Private Shared Function MakeLnk(target As String, Optional driveType As Integer = 3, Optional args As String = "", Optional network As Boolean = False) As Byte()
        Dim ms As New MemoryStream()
        Dim w As New BinaryWriter(ms)
        Dim flags As UInteger = &H2UI Or &H80UI
        If args <> "" Then flags = flags Or &H20UI
        w.Write(&H4CUI)
        w.Write(New Byte(15) {})
        w.Write(flags)
        w.Write(New Byte(76 - 24 - 1) {})
        ' LinkInfo: header 0x1C, VolumeID right after, then the ANSI path
        Dim pathBytes = Encoding.Latin1.GetBytes(target & ChrW(0))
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
            Assert.False(ShortcutsCore.IsBroken(ShortcutsCore.ReadLnk(MakeLnk(missing, 3, "", True))))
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
End Class
