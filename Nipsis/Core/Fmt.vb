Imports System.Globalization

''' <summary>Number formatting shared by the pages.</summary>
Public Module Fmt
    Private ReadOnly Units As String() = {"B", "KB", "MB", "GB", "TB"}

    ''' <summary>1536 -> "1.5 KB" (Greek: "1,5 KB").</summary>
    Public Function Bytes(n As Long) As String
        If n < 0 Then n = 0
        Dim v As Double = n
        Dim i As Integer = 0
        While v >= 1024 AndAlso i < Units.Length - 1
            v /= 1024
            i += 1
        End While
        Dim culture As CultureInfo = If(Lang.IsGreek, CultureInfo.GetCultureInfo("el-GR"), CultureInfo.InvariantCulture)
        If i = 0 Then Return n.ToString(culture) & " B"
        Return v.ToString(If(v >= 100, "0", "0.#"), culture) & " " & Units(i)
    End Function
End Module
