Imports System.Collections.Generic
Imports System.Runtime.InteropServices
Imports System.Text
Imports System.Windows.Forms

''' <summary>
''' Drag and drop of files from Explorer onto a control. Nipsis runs as administrator, and Windows blocks normal
''' (OLE) drag and drop from Explorer into such programs; the older WM_DROPFILES message still works once it is
''' allowed through, so that is what is used here.
''' </summary>
Public Class FileDrop
    Inherits NativeWindow

    <DllImport("shell32.dll")>
    Private Shared Sub DragAcceptFiles(hWnd As IntPtr, fAccept As Boolean)
    End Sub
    <DllImport("shell32.dll", CharSet:=CharSet.Unicode)>
    Private Shared Function DragQueryFile(hDrop As IntPtr, iFile As UInteger, lpszFile As StringBuilder, cch As Integer) As UInteger
    End Function
    <DllImport("shell32.dll")>
    Private Shared Sub DragFinish(hDrop As IntPtr)
    End Sub
    <DllImport("user32.dll")>
    Private Shared Function ChangeWindowMessageFilterEx(hWnd As IntPtr, msg As UInteger, action As UInteger, pChangeFilterStruct As IntPtr) As Boolean
    End Function

    Private Const WM_DROPFILES As Integer = &H233
    Private Const WM_COPYDATA As UInteger = &H4A
    Private Const WM_COPYGLOBALDATA As UInteger = &H49
    Private Const MSGFLT_ALLOW As UInteger = 1

    Private ReadOnly _onDrop As Action(Of List(Of String))
    Private ReadOnly _control As Control

    Private Sub New(c As Control, onDrop As Action(Of List(Of String)))
        _control = c
        _onDrop = onDrop
        AddHandler c.HandleCreated, Sub() Hook()
        AddHandler c.HandleDestroyed, Sub() ReleaseHandle()
        If c.IsHandleCreated Then Hook()
    End Sub

    ' kept here so the garbage collector never removes a helper while its control is alive
    Private Shared ReadOnly Alive As New List(Of FileDrop)

    Public Shared Sub Enable(c As Control, onDrop As Action(Of List(Of String)))
        Dim d As New FileDrop(c, onDrop)
        Alive.Add(d)
        AddHandler c.Disposed, Sub() Alive.Remove(d)
    End Sub

    Private Sub Hook()
        If Handle <> IntPtr.Zero Then ReleaseHandle()
        AssignHandle(_control.Handle)
        Try
            ChangeWindowMessageFilterEx(_control.Handle, WM_DROPFILES, MSGFLT_ALLOW, IntPtr.Zero)
            ChangeWindowMessageFilterEx(_control.Handle, WM_COPYDATA, MSGFLT_ALLOW, IntPtr.Zero)
            ChangeWindowMessageFilterEx(_control.Handle, WM_COPYGLOBALDATA, MSGFLT_ALLOW, IntPtr.Zero)
            DragAcceptFiles(_control.Handle, True)
        Catch
        End Try
    End Sub

    Protected Overrides Sub WndProc(ByRef m As Message)
        If m.Msg = WM_DROPFILES Then
            Dim files As New List(Of String)
            Try
                Dim count As UInteger = DragQueryFile(m.WParam, &HFFFFFFFFUI, Nothing, 0)
                For i As UInteger = 0 To If(count = 0UI, 0UI, count - 1UI)
                    If count = 0UI Then Exit For
                    Dim len As Integer = CInt(DragQueryFile(m.WParam, i, Nothing, 0))
                    Dim sb As New StringBuilder(len + 1)
                    DragQueryFile(m.WParam, i, sb, sb.Capacity)
                    files.Add(sb.ToString())
                Next
            Finally
                DragFinish(m.WParam)
            End Try
            If files.Count > 0 Then _onDrop(files)
            Return
        End If
        MyBase.WndProc(m)
    End Sub
End Class
