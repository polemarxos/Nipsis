Imports System.IO

''' <summary>
''' Tiny file logger: %AppData%\Nipsis\app.log (rotated at 1 MB). Only errors and actions that change something are
''' written, so the app does not write to the disk all the time.
''' </summary>
Public Module Log
    Private ReadOnly _lock As New Object()

    Public Sub Write(message As String, Optional ex As Exception = Nothing)
        Try
            SyncLock _lock
                Dim dir As String = AppSettings.DataFolder()
                Directory.CreateDirectory(dir)
                Dim f As String = Path.Combine(dir, "app.log")
                If File.Exists(f) AndAlso New FileInfo(f).Length > 1024L * 1024 Then
                    File.Copy(f, f & ".old", True)
                    File.Delete(f)
                End If
                Dim line As String = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") & "  " & message
                If ex IsNot Nothing Then line &= "  [" & ex.GetType().Name & ": " & ex.Message & "]"
                File.AppendAllText(f, line & Environment.NewLine)
            End SyncLock
        Catch
            ' logging must never throw
        End Try
    End Sub
End Module
