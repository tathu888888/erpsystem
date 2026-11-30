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
        Public Property QtyCompleted As Decimal
        Public Property CompletionCost As Decimal
        Public Property WipBalance As Decimal
    End Class

    ' 検証済みのID5・初回30個専用。現在はROLLBACKモードのみ公開する。
    Public Function TestFirstPartialCompletion(workOrderId As Integer) As CompletionResult
        If workOrderId <> 5 Then
            Throw New InvalidOperationException("現在のテストは製造指図ID5専用です。")
        End If

        Dim result As CompletionResult = Nothing

        Using conn As New MySqlConnection(_connectionString)
            conn.Open()
            ' トランザクションはストアドプロシージャ側で管理する。
            Using cmd As New MySqlCommand("CALL sunstar.sp_test_partial_completion_5(@p_commit);", conn)
                cmd.CommandType = CommandType.Text
                cmd.CommandTimeout = 60
                cmd.Parameters.Add("@p_commit", MySqlDbType.Byte).Value = 0

                Using reader As MySqlDataReader = cmd.ExecuteReader()
                    ' 複数のSELECT結果をすべて読み、最後のresultを取得する。
                    Do
                        Dim resultOrdinal As Integer = FindColumn(reader, "result")
                        While reader.Read()
                            If resultOrdinal >= 0 Then
                                result = New CompletionResult With {
                                    .ResultMessage = reader.GetString(resultOrdinal),
                                    .WorkOrderId = Convert.ToInt32(reader("wo_id")),
                                    .QtyCompleted = Convert.ToDecimal(reader("qty_completed")),
                                    .CompletionCost = Convert.ToDecimal(reader("completion_cost")),
                                    .WipBalance = Convert.ToDecimal(reader("wip_balance"))
                                }
                            End If
                        End While
                    Loop While reader.NextResult()
                End Using
            End Using
        End Using

        If result Is Nothing OrElse
            result.ResultMessage <> "COMPLETION TEST SUCCESS - ROLLBACK" OrElse
            result.WorkOrderId <> workOrderId OrElse
            result.QtyCompleted <> 30D OrElse
            result.CompletionCost <> 13200D OrElse
            result.WipBalance <> 8800D Then
            Throw New InvalidOperationException("テストの正常終了結果を確認できませんでした。DB状態を確認してください。")
        End If
        Return result
    End Function

    Private Shared Function FindColumn(reader As MySqlDataReader, columnName As String) As Integer
        For i As Integer = 0 To reader.FieldCount - 1
            If String.Equals(reader.GetName(i), columnName, StringComparison.OrdinalIgnoreCase) Then
                Return i
            End If
        Next
        Return -1
    End Function
End Class
