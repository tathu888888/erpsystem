Option Strict On
Option Explicit On

Imports System
Imports System.Data
Imports MySql.Data.MySqlClient

Public NotInheritable Class BackflushService
    Private ReadOnly _cs As String

    Public Sub New(connectionString As String)
        If String.IsNullOrWhiteSpace(connectionString) Then Throw New ArgumentException("DB接続文字列が未設定です。", NameOf(connectionString))
        _cs = connectionString
    End Sub

    Public Function GetState(id As Integer) As CompletionService.OrderState
        If id <= 0 Then Throw New ArgumentOutOfRangeException(NameOf(id))
        Using conn As New MySqlConnection(_cs)
            conn.Open()
            Using cmd As New MySqlCommand("SELECT h.qty_planned,h.qty_completed,h.status,(SELECT COUNT(*) FROM sunstar.work_order_line l WHERE l.wo_id=h.wo_id AND l.is_active=1) AS line_count,(SELECT COUNT(*) FROM sunstar.work_order_line l WHERE l.wo_id=h.wo_id AND l.is_active=1 AND l.issue_method='BACKFLUSH') AS bf_count FROM sunstar.work_order_header h WHERE h.wo_id=@id", conn)
                cmd.CommandTimeout = 60
                cmd.Parameters.Add("@id", MySqlDbType.UInt32).Value = CUInt(id)
                Using r = cmd.ExecuteReader()
                    If Not r.Read() Then Throw New InvalidOperationException("製造指図が存在しません。")
                    If Convert.ToInt32(r("line_count")) = 0 OrElse Convert.ToInt32(r("line_count")) <> Convert.ToInt32(r("bf_count")) Then Throw New InvalidOperationException("全有効材料がBACKFLUSH方式の製造指図を選択してください。")
                    Return New CompletionService.OrderState With {.PlannedQty = Convert.ToDecimal(r("qty_planned")), .CompletedQty = Convert.ToDecimal(r("qty_completed")), .Status = Convert.ToString(r("status"))}
                End Using
            End Using
        End Using
    End Function

    Public Function ExecuteBackflush(id As Integer, qty As Decimal, expectedCompleted As Decimal, commitMode As Boolean) As CompletionService.CompletionResult
        If id <= 0 Then Throw New ArgumentOutOfRangeException(NameOf(id))
        If qty <= 0D OrElse qty <> Decimal.Truncate(qty) OrElse qty > Integer.MaxValue Then Throw New ArgumentOutOfRangeException(NameOf(qty))
        If expectedCompleted < 0D OrElse expectedCompleted <> Decimal.Truncate(expectedCompleted) OrElse expectedCompleted + qty > 999999999999D Then Throw New ArgumentOutOfRangeException(NameOf(expectedCompleted))
        Dim result As CompletionService.CompletionResult = Nothing
        Using conn As New MySqlConnection(_cs)
            conn.Open()
            Using cmd As New MySqlCommand("CALL sunstar.sp_work_order_backflush(@id,@qty,@expected,@mode);", conn)
                cmd.CommandType = CommandType.Text
                cmd.CommandTimeout = 60
                cmd.Parameters.Add("@id", MySqlDbType.UInt32).Value = CUInt(id)
                Dim p = cmd.Parameters.Add("@qty", MySqlDbType.Decimal)
                p.Precision = 18
                p.Scale = 6
                p.Value = qty
                p = cmd.Parameters.Add("@expected", MySqlDbType.Decimal)
                p.Precision = 18
                p.Scale = 6
                p.Value = expectedCompleted
                cmd.Parameters.Add("@mode", MySqlDbType.Byte).Value = CByte(If(commitMode, 1, 0))
                Using r As MySqlDataReader = cmd.ExecuteReader()
                    Do
                        Dim ordinal As Integer = -1
                        For i As Integer = 0 To r.FieldCount - 1
                            If String.Equals(r.GetName(i), "result", StringComparison.OrdinalIgnoreCase) Then ordinal = i
                        Next
                        While r.Read()
                            If ordinal >= 0 Then
                                If result IsNot Nothing Then Throw New InvalidOperationException("結果が複数返されました。")
                                result = New CompletionService.CompletionResult With {
                                    .ResultMessage = r.GetString(ordinal),
                                    .WorkOrderId = Convert.ToInt32(r("wo_id")),
                                    .CompletionQty = Convert.ToDecimal(r("completion_qty")),
                                    .QtyCompleted = Convert.ToDecimal(r("qty_completed")),
                                    .CompletionCost = Convert.ToDecimal(r("completion_cost")),
                                    .UnitCost = Convert.ToDecimal(r("unit_cost")),
                                    .WipBalance = Convert.ToDecimal(r("wip_balance"))
                                }
                            End If
                        End While
                    Loop While r.NextResult()
                End Using
            End Using
        End Using
        Dim expectedMessage = If(commitMode, "BACKFLUSH COMMIT SUCCESS", "BACKFLUSH TEST SUCCESS - ROLLBACK")
        If result Is Nothing OrElse result.ResultMessage <> expectedMessage OrElse result.WorkOrderId <> id OrElse result.CompletionQty <> qty OrElse result.QtyCompleted <> expectedCompleted + qty OrElse result.CompletionCost <= 0D OrElse result.UnitCost < 0D OrElse result.WipBalance <> 0D Then Throw New InvalidOperationException("正常終了を確認できません。再実行前にDB状態を確認してください。")
        Return result
    End Function
End Class
