Imports System.IO

''' <summary>A temporary folder that is removed after the test.</summary>
Public Class TestDir
    Implements IDisposable

    Public ReadOnly Property Path As String

    Public Sub New()
        Path = IO.Path.Combine(IO.Path.GetTempPath(), "nipsis-test-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(Path)
        AppSettings.FolderOverride = IO.Path.Combine(Path, "_settings")
    End Sub

    Public Function File(name As String, content As String, Optional ageHours As Integer = 0) As String
        Dim p As String = IO.Path.Combine(Path, name)
        Directory.CreateDirectory(IO.Path.GetDirectoryName(p))
        IO.File.WriteAllText(p, content)
        If ageHours > 0 Then IO.File.SetLastWriteTime(p, DateTime.Now.AddHours(-ageHours))
        Return p
    End Function

    Public Function Bytes(name As String, data As Byte()) As String
        Dim p As String = IO.Path.Combine(Path, name)
        Directory.CreateDirectory(IO.Path.GetDirectoryName(p))
        IO.File.WriteAllBytes(p, data)
        Return p
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        Try
            Directory.Delete(Path, True)
        Catch
        End Try
    End Sub
End Class
