Option Strict On
Option Explicit On
Imports System
Imports MySql.Data.MySqlClient

Public NotInheritable Class ManualIssueService
    Private ReadOnly _cs As String
    Public Sub New(connectionString As String)
        _cs = connectionString
    End Sub
    Public NotInheritable Class IssueState
        Public Property Planned As Decimal
        Public Property Issued As Decimal
        Public Property Status As String
    End Class
    Public NotInheritable Class IssueResult
        Public Property Message As String
        Public Property OrderId As Integer
        Public Property Qty As Decimal
        Public Property Issued As Decimal
        Public Property Cost As Decimal
        Public Property Wip As Decimal
    End Class
    Public Function GetState(id As Integer) As IssueState
        Using conn As New MySqlConnection(_cs)
            conn.Open()
            Using cmd As New MySqlCommand("SELECT h.qty_planned,h.status,(SELECT COALESCE(SUM(e.qty_basis),0) FROM sunstar.work_order_event e WHERE e.wo_id=h.wo_id AND e.event_type='ISSUE') AS issued FROM sunstar.work_order_header h WHERE h.wo_id=@id", conn)
                cmd.Parameters.Add("@id", MySqlDbType.UInt32).Value = CUInt(id)
                Using r = cmd.ExecuteReader()
                    If Not r.Read() Then Throw New InvalidOperationException("製造指図が存在しません。")
                    Return New IssueState With {.Planned = Convert.ToDecimal(r("qty_planned")), .Issued = Convert.ToDecimal(r("issued")), .Status = Convert.ToString(r("status"))}
                End Using
            End Using
        End Using
    End Function
    Public Function ExecuteIssue(id As Integer, qty As Decimal, expectedIssued As Decimal, commit As Boolean) As IssueResult
        If id <= 0 OrElse qty <= 0D OrElse qty <> Decimal.Truncate(qty) OrElse qty > Integer.MaxValue OrElse expectedIssued < 0D OrElse expectedIssued <> Decimal.Truncate(expectedIssued) Then Throw New ArgumentException("製造指図IDまたは払出数量が不正です。")
        Dim result As IssueResult = Nothing
        Using conn As New MySqlConnection(_cs)
            conn.Open()
            Using cmd As New MySqlCommand("CALL sunstar.sp_work_order_manual_issue(@id,@qty,@expected,@mode);", conn)
                cmd.CommandTimeout = 60
                cmd.Parameters.Add("@id", MySqlDbType.UInt32).Value = CUInt(id)
                For Each name As String In New String() {"@qty", "@expected"}
                    Dim p = cmd.Parameters.Add(name, MySqlDbType.Decimal)
                    p.Precision = 18
                    p.Scale = 6
                    p.Value = If(name = "@qty", qty, expectedIssued)
                Next
                cmd.Parameters.Add("@mode", MySqlDbType.Byte).Value = CByte(If(commit, 1, 0))
                Using r = cmd.ExecuteReader()
                    Do
                        Dim ordinal As Integer = -1
                        For i As Integer = 0 To r.FieldCount - 1
                            If String.Equals(r.GetName(i), "result", StringComparison.OrdinalIgnoreCase) Then ordinal = i
                        Next
                        While r.Read()
                            If ordinal >= 0 Then
                                If result IsNot Nothing Then Throw New InvalidOperationException("結果が重複しています。")
                                result = New IssueResult With {.Message = r.GetString(ordinal), .OrderId = Convert.ToInt32(r("wo_id")), .Qty = Convert.ToDecimal(r("issue_qty")), .Issued = Convert.ToDecimal(r("qty_issued_basis")), .Cost = Convert.ToDecimal(r("issue_cost")), .Wip = Convert.ToDecimal(r("wip_balance"))}
                            End If
                        End While
                    Loop While r.NextResult()
                End Using
            End Using
        End Using
        If result Is Nothing OrElse result.Message <> If(commit, "ISSUE COMMIT SUCCESS", "ISSUE TEST SUCCESS - ROLLBACK") OrElse result.OrderId <> id OrElse result.Qty <> qty OrElse result.Issued <> expectedIssued + qty OrElse result.Cost <= 0D OrElse result.Wip < 0D Then Throw New InvalidOperationException("正常終了を確認できません。再実行前にDBを確認してください。")
        Return result
    End Function
End Class
