Option Strict On
Option Explicit On

Imports System
Imports System.Data
Imports MySql.Data.MySqlClient

Public NotInheritable Class CompletionService
    Private ReadOnly _connectionString As String

    Public Sub New(connectionString As String)
        If String.IsNullOrWhiteSpace(connectionString) Then
            Throw New ArgumentException("DB接続文字列が未設定です。", NameOf(connectionString))
        End If
        _connectionString = connectionString
    End Sub

    Public NotInheritable Class CompletionResult
        Public Property ResultMessage As String
        Public Property WorkOrderId As Integer
        Public Property CompletionQty As Decimal
        Public Property QtyCompleted As Decimal
        Public Property CompletionCost As Decimal
        Public Property UnitCost As Decimal
        Public Property WipBalance As Decimal
    End Class

    Public NotInheritable Class OrderState
        Public Property PlannedQty As Decimal
        Public Property CompletedQty As Decimal
        Public Property Status As String
    End Class

    Public Function GetOrderState(workOrderId As Integer) As OrderState
        If workOrderId <= 0 Then Throw New ArgumentOutOfRangeException(NameOf(workOrderId))
        Using conn As New MySqlConnection(_connectionString)
            conn.Open()
            Using cmd As New MySqlCommand("SELECT qty_planned,qty_completed,status FROM sunstar.work_order_header WHERE wo_id=@id;", conn)
                cmd.CommandTimeout = 60
                cmd.Parameters.Add("@id", MySqlDbType.UInt32).Value = CUInt(workOrderId)
                Using reader = cmd.ExecuteReader()
                    If Not reader.Read() Then Throw New InvalidOperationException("製造指図が存在しません。")
                    Return New OrderState With {
                        .PlannedQty = Convert.ToDecimal(reader("qty_planned")),
                        .CompletedQty = Convert.ToDecimal(reader("qty_completed")),
                        .Status = Convert.ToString(reader("status"))
                    }
                End Using
            End Using
        End Using
    End Function

    Public Function TestCompletion(workOrderId As Integer, completionQty As Decimal) As CompletionResult
        Return ExecuteCompletion(workOrderId, completionQty, False, 0D)
    End Function

    Public Function CommitCompletion(workOrderId As Integer, completionQty As Decimal, expectedCompleted As Decimal) As CompletionResult
        If expectedCompleted < 0D OrElse expectedCompleted <> Decimal.Truncate(expectedCompleted) Then
            Throw New ArgumentOutOfRangeException(NameOf(expectedCompleted))
        End If
        Return ExecuteCompletion(workOrderId, completionQty, True, expectedCompleted)
    End Function

    Private Function ExecuteCompletion(workOrderId As Integer, completionQty As Decimal, commitMode As Boolean, expectedCompleted As Decimal) As CompletionResult
        If workOrderId <= 0 Then Throw New ArgumentOutOfRangeException(NameOf(workOrderId))
        If completionQty <= 0D OrElse completionQty <> Decimal.Truncate(completionQty) OrElse completionQty > Integer.MaxValue Then
            Throw New ArgumentOutOfRangeException(NameOf(completionQty), "完成数量は正の整数で指定してください。")
        End If

        Dim result As CompletionResult = Nothing
        Using conn As New MySqlConnection(_connectionString)
            conn.Open()
            Dim sql As String = If(commitMode,
                "CALL sunstar.sp_work_order_completion(@p_wo_id, @p_complete_qty, @p_expected_completed);",
                "CALL sunstar.sp_test_work_order_completion(@p_wo_id, @p_complete_qty);")
            Using cmd As New MySqlCommand(sql, conn)
                cmd.CommandType = CommandType.Text
                cmd.CommandTimeout = 60
                cmd.Parameters.Add("@p_wo_id", MySqlDbType.UInt32).Value = CUInt(workOrderId)
                Dim qtyParam = cmd.Parameters.Add("@p_complete_qty", MySqlDbType.Decimal)
                qtyParam.Precision = 18
                qtyParam.Scale = 6
                qtyParam.Value = completionQty
                If commitMode Then
                    Dim expectedParam = cmd.Parameters.Add("@p_expected_completed", MySqlDbType.Decimal)
                    expectedParam.Precision = 18
                    expectedParam.Scale = 6
                    expectedParam.Value = expectedCompleted
                End If

                Using reader As MySqlDataReader = cmd.ExecuteReader()
                    Do
                        Dim resultOrdinal As Integer = FindColumn(reader, "result")
                        While reader.Read()
                            If resultOrdinal >= 0 Then
                                If result IsNot Nothing Then Throw New InvalidOperationException("結果が複数返されました。")
                                result = New CompletionResult With {
                                    .ResultMessage = reader.GetString(resultOrdinal),
                                    .WorkOrderId = Convert.ToInt32(reader("wo_id")),
                                    .CompletionQty = Convert.ToDecimal(reader("completion_qty")),
                                    .QtyCompleted = Convert.ToDecimal(reader("qty_completed")),
                                    .CompletionCost = Convert.ToDecimal(reader("completion_cost")),
                                    .UnitCost = Convert.ToDecimal(reader("unit_cost")),
                                    .WipBalance = Convert.ToDecimal(reader("wip_balance"))
                                }
                            End If
                        End While
                    Loop While reader.NextResult()
                End Using
            End Using
        End Using

        Dim expectedMessage As String = If(commitMode, "COMPLETION COMMIT SUCCESS", "COMPLETION TEST SUCCESS - ROLLBACK")
        If result Is Nothing OrElse
            result.ResultMessage <> expectedMessage OrElse
            result.WorkOrderId <> workOrderId OrElse
            result.CompletionQty <> completionQty OrElse
            result.QtyCompleted < completionQty OrElse
            (commitMode AndAlso result.QtyCompleted <> expectedCompleted + completionQty) OrElse
            result.CompletionCost <= 0D OrElse result.WipBalance < 0D Then
            Throw New InvalidOperationException("正常終了を確認できませんでした。再実行前にDB状態を確認してください。")
        End If
        Return result
    End Function

    ' 旧呼出元との互換性を維持する。旧メソッドもテストのみ。
    Public Function TestFirstPartialCompletion(workOrderId As Integer) As CompletionResult
        If workOrderId <> 5 Then Throw New InvalidOperationException("旧テストはID5専用です。")
        Return TestCompletion(workOrderId, 30D)
    End Function

    Private Shared Function FindColumn(reader As MySqlDataReader, columnName As String) As Integer
        For i As Integer = 0 To reader.FieldCount - 1
            If String.Equals(reader.GetName(i), columnName, StringComparison.OrdinalIgnoreCase) Then Return i
        Next
        Return -1
    End Function
End Class
