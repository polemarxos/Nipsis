Imports System.IO
Imports System.Security.Cryptography
Imports Xunit

Public Class EncryptTests
    Private Const Fast As Integer = 1000

    Private Shared Function RoundTrip(d As TestDir, data As Byte(), chunk As Integer) As Byte()
        Dim src = d.Bytes("in/My file ά.bin", data)
        Dim enc = Path.Combine(d.Path, "x.nipsis")
        EncryptCore.EncryptFile(src, enc, "correct horse", Nothing, Nothing, Fast, chunk)
        Assert.True(EncryptCore.IsEncryptedFile(enc))
        Dim outDir = Directory.CreateDirectory(Path.Combine(d.Path, "out")).FullName
        Dim result = EncryptCore.DecryptFile(enc, outDir, "correct horse")
        Assert.Equal("My file ά.bin", Path.GetFileName(result))
        Return File.ReadAllBytes(result)
    End Function

    <Theory>
    <InlineData(0, 64)>
    <InlineData(1, 64)>
    <InlineData(62, 64)>
    <InlineData(64, 64)>
    <InlineData(1000, 64)>
    <InlineData(200000, 65536)>
    Public Sub ContentSurvives(size As Integer, chunk As Integer)
        Using d As New TestDir()
            Dim data = RandomNumberGenerator.GetBytes(size)
            Assert.Equal(data, RoundTrip(d, data, chunk))
        End Using
    End Sub

    <Fact>
    Public Sub WrongPasswordIsRefusedAndLeavesNothing()
        Using d As New TestDir()
            Dim src = d.File("a.txt", "secret")
            Dim enc = Path.Combine(d.Path, "a.nipsis")
            EncryptCore.EncryptFile(src, enc, "right", Nothing, Nothing, Fast, 64)
            Dim outDir = Directory.CreateDirectory(Path.Combine(d.Path, "out")).FullName
            Assert.Throws(Of EncryptCore.WrongPasswordException)(Function() EncryptCore.DecryptFile(enc, outDir, "wrong"))
            Assert.Empty(Directory.GetFiles(outDir))
        End Using
    End Sub

    <Fact>
    Public Sub ChangedOrCutFilesAreDetected()
        Using d As New TestDir()
            Dim src = d.Bytes("a.bin", RandomNumberGenerator.GetBytes(500))
            Dim enc = Path.Combine(d.Path, "a.nipsis")
            EncryptCore.EncryptFile(src, enc, "pw", Nothing, Nothing, Fast, 64)
            Dim outDir = Directory.CreateDirectory(Path.Combine(d.Path, "out")).FullName
            Dim good = File.ReadAllBytes(enc)

            Dim flipped = CType(good.Clone(), Byte())
            flipped(200) = flipped(200) Xor CByte(1)
            File.WriteAllBytes(enc, flipped)
            Assert.Throws(Of EncryptCore.WrongPasswordException)(Function() EncryptCore.DecryptFile(enc, outDir, "pw"))

            ' cut exactly after a whole piece: still noticed, because the last piece is marked as last
            Dim pieces = 35 + 3 * (64 + 16)
            File.WriteAllBytes(enc, good.Take(pieces).ToArray())
            Assert.Throws(Of EncryptCore.WrongPasswordException)(Function() EncryptCore.DecryptFile(enc, outDir, "pw"))
            Assert.Empty(Directory.GetFiles(outDir))
        End Using
    End Sub

    <Fact>
    Public Sub NamesCannotLeaveTheFolder()
        Assert.Equal("passwd", EncryptCore.SafeFileName("../../etc/passwd", "x"))
        Assert.Equal("evil.exe", EncryptCore.SafeFileName("C:\Windows\evil.exe", "x"))
        Assert.Equal("fallback", EncryptCore.SafeFileName("..", "fallback"))
        Assert.Equal("fallback", EncryptCore.SafeFileName("", "fallback"))
    End Sub

    <Fact>
    Public Sub ExistingFilesAreNotOverwritten()
        Using d As New TestDir()
            Dim p = d.File("a.txt", "1")
            Assert.Equal(Path.Combine(d.Path, "a (2).txt"), EncryptCore.UniquePath(p))
        End Using
    End Sub
End Class
