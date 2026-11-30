Option Strict On
Option Explicit On

Imports System
Imports System.Threading.Tasks
Imports System.Windows.Forms

Partial Public Class frmWorkOrder
    ' 既存のfooter.Controls.Add(btnReloadLines)の直後で呼び出す。
    Private Sub AddPartialCompletionTestButton(footer As FlowLayoutPanel)
        Dim btn As New Button With {
            .Name = "btnPartialCompletionTest",
            .Text = "30個完成テスト",
            .Width = 160,
            .Height = 40
        }
        AddHandler btn.Click, AddressOf PartialCompletionTest_Click
        footer.Controls.Add(btn)
    End Sub

    Private Async Sub PartialCompletionTest_Click(sender As Object, e As EventArgs)
        If _woId <> 5 Then
            MessageBox.Show(Me, "現在のテストは製造指図ID5専用です。", "製造完了テスト", MessageBoxButtons.OK, MessageBoxIcon.Information)
            Return
        End If

        Dim orderId As Integer = _woId
        Dim result As CompletionService.CompletionResult = Nothing
        Dim errorMessage As String = Nothing
        Me.Enabled = False
        Me.UseWaitCursor = True
        Try
            Dim service As New CompletionService(_connStr)
            result = Await Task.Run(Function() service.TestFirstPartialCompletion(orderId))
        Catch ex As Exception
            errorMessage = ex.Message
        Finally
            If Not Me.IsDisposed Then
                Me.UseWaitCursor = False
                Me.Enabled = True
            End If
        End Try

        If Me.IsDisposed Then Return
        If errorMessage IsNot Nothing Then
            MessageBox.Show(Me, "正常終了を確認できませんでした。" & vbCrLf & errorMessage, "製造完了テスト", MessageBoxButtons.OK, MessageBoxIcon.Error)
            Return
        End If

        MessageBox.Show(Me,
            "製造完了テスト成功（ROLLBACK済み）" & vbCrLf &
            $"製造指図ID：{result.WorkOrderId}" & vbCrLf &
            $"完成数量：{result.QtyCompleted:N0} 個" & vbCrLf &
            $"製造原価：{result.CompletionCost:N2} 円" & vbCrLf &
            $"WIP残高：{result.WipBalance:N2} 円" & vbCrLf &
            "在庫・会計データは確定されていません。",
            "製造完了テスト", MessageBoxButtons.OK, MessageBoxIcon.Information)
    End Sub
End Class
