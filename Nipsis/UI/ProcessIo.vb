Imports System.Runtime.InteropServices

''' <summary>How much this process has written so far (all its writes: files, and pipes to programs it runs).</summary>
Public Module ProcessIo

    <StructLayout(LayoutKind.Sequential)>
    Private Structure IO_COUNTERS
        Public ReadOperationCount As ULong
        Public WriteOperationCount As ULong
        Public OtherOperationCount As ULong
        Public ReadTransferCount As ULong
        Public WriteTransferCount As ULong
        Public OtherTransferCount As ULong
    End Structure

    <DllImport("kernel32.dll")>
    Private Function GetProcessIoCounters(h As IntPtr, ByRef c As IO_COUNTERS) As Boolean
    End Function

    <DllImport("kernel32.dll")>
    Private Function GetCurrentProcess() As IntPtr
    End Function

    Public Function BytesWritten() As Long
        Try
            Dim c As New IO_COUNTERS
            If GetProcessIoCounters(GetCurrentProcess(), c) Then Return CLng(c.WriteTransferCount)
        Catch
        End Try
        Return 0
    End Function

    Public Function BytesRead() As Long
        Try
            Dim c As New IO_COUNTERS
            If GetProcessIoCounters(GetCurrentProcess(), c) Then Return CLng(c.ReadTransferCount)
        Catch
        End Try
        Return 0
    End Function
End Module
