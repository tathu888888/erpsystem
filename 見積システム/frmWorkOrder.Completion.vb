Option Strict On
Option Explicit On

Imports System
Imports System.Drawing
Imports System.Threading.Tasks
Imports System.Windows.Forms

Partial Public Class frmWorkOrder
    Private _completionBusy As Boolean
    Private _completionTestButton As Button
    Private _completionCommitButton As Button

    Private Sub SetCompletionBusy(busy As Boolean)
        _completionBusy = busy
        If _completionTestButton IsNot Nothing AndAlso Not _completionTestButton.IsDisposed Then _completionTestButton.Enabled = Not busy
        If _completionCommitButton IsNot Nothing AndAlso Not _completionCommitButton.IsDisposed Then _completionCommitButton.Enabled = Not busy
    End Sub
    ' 既存の呼出 AddPartialCompletionTestButton(footer) は変更不要。
    Private Sub AddPartialCompletionTestButton(footer As FlowLayoutPanel)
        Dim btn As New Button With {
            .Name = "btnPartialCompletionTest",
            .Text = "製造完了テスト",
            .Width = 170,
            .Height = 40
        }
        AddHandler btn.Click, AddressOf PartialCompletionTest_Click
        footer.Controls.Add(btn)
        _completionTestButton = btn
        _completionCommitButton = New Button With {
            .Name = "btnCompletionCommit",
            .Text = "製造完了確定",
            .Width = 170,
            .Height = 40
        }
        AddHandler _completionCommitButton.Click, AddressOf CompletionCommit_Click
        footer.Controls.Add(_completionCommitButton)
    End Sub

    Private Async Sub PartialCompletionTest_Click(sender As Object, e As EventArgs)
        If _completionBusy Then Return
        Dim btn As Button = DirectCast(sender, Button)
        Dim orderId As Integer = _woId
        If orderId <= 0 Then
            MessageBox.Show(Me, "保存済みの製造指図を選択してください。", "製造完了テスト")
            Return
        End If

        Dim qty As Decimal
        If Not TryGetCompletionTestQty(orderId, qty) Then Return
        SetCompletionBusy(True)
        btn.Text = "実行中..."
        Me.Text = "製造完了テスト実行中..."
        Try
            Dim service As New CompletionService(_connStr)
            Dim result = Await Task.Run(Function() service.TestCompletion(orderId, qty))
            If Me.IsDisposed OrElse Me.Disposing Then Return
            Me.Text = $"テスト成功：{result.CompletionQty:N0}個 / WIP {result.WipBalance:N2}円（ROLLBACK）"
            Me.Activate()
            MessageBox.Show(Me,
                "製造完了テスト成功（ROLLBACK済み）" & vbCrLf &
                $"製造指図ID：{result.WorkOrderId}" & vbCrLf &
                $"今回完成数量：{result.CompletionQty:N0} 個" & vbCrLf &
                $"累積完成数量（試算）：{result.QtyCompleted:N0} 個" & vbCrLf &
                $"製造原価：{result.CompletionCost:N2} 円" & vbCrLf &
                $"完成品移動平均原価：{result.UnitCost:N6} 円" & vbCrLf &
                $"WIP残高：{result.WipBalance:N2} 円" & vbCrLf &
                "DBへの変更は確定していません。",
                "製造完了テスト", MessageBoxButtons.OK, MessageBoxIcon.None)
        Catch ex As Exception
            If Not Me.IsDisposed AndAlso Not Me.Disposing Then
                Me.Text = "製造完了テスト失敗"
                Me.Activate()
                MessageBox.Show(Me, ex.Message, "製造完了テスト失敗", MessageBoxButtons.OK, MessageBoxIcon.None)
            End If
        Finally
            If Not btn.IsDisposed Then
                btn.Text = "製造完了テスト"
            End If
            SetCompletionBusy(False)
        End Try
    End Sub

    Private Async Sub CompletionCommit_Click(sender As Object, e As EventArgs)
        If _completionBusy Then Return
        Dim orderId As Integer = _woId
        If orderId <= 0 Then
            MessageBox.Show(Me, "保存済みの製造指図を選択してください。", "製造完了確定")
            Return
        End If

        SetCompletionBusy(True)
        Dim callStarted As Boolean = False
        Dim committed As Boolean = False
        Try
            Dim service As New CompletionService(_connStr)
            Dim state = Await Task.Run(Function() service.GetOrderState(orderId))
            If Me.IsDisposed OrElse Me.Disposing Then Return
            If _woId <> orderId Then Throw New InvalidOperationException("製造指図が変更されました。")
            If state.Status <> "IN_PROGRESS" OrElse state.CompletedQty >= state.PlannedQty Then
                Throw New InvalidOperationException("製造中の未完了製造指図のみ確定できます。")
            End If
            Dim qty As Decimal
            If Not TryGetCompletionTestQty(orderId, qty, True, state.PlannedQty - state.CompletedQty) Then Return
            If _woId <> orderId Then Throw New InvalidOperationException("製造指図が変更されました。")
            Dim answer = MessageBox.Show(Me,
                $"製造指図ID：{orderId}" & vbCrLf &
                $"現在の累積完成数量：{state.CompletedQty:N0} 個" & vbCrLf &
                $"今回の完成数量：{qty:N0} 個" & vbCrLf &
                $"確定後の累積完成数量：{state.CompletedQty + qty:N0} 個" & vbCrLf & vbCrLf &
                "在庫・原価・会計仕訳を確定します。開発用DBであり、在庫差額と会計期間の確認が済んでいますか？",
                "製造完了確定", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2)
            If answer <> DialogResult.Yes Then Return
            _completionCommitButton.Text = "確定処理中..."
            callStarted = True
            Dim result = Await Task.Run(Function() service.CommitCompletion(orderId, qty, state.CompletedQty))
            committed = True
            If Me.IsDisposed OrElse Me.Disposing Then Return
            Dim message As String = "製造完了確定成功（COMMIT済み）" & vbCrLf &
                $"製造指図ID：{result.WorkOrderId}" & vbCrLf &
                $"今回完成数量：{result.CompletionQty:N0} 個" & vbCrLf &
                $"累積完成数量：{result.QtyCompleted:N0} 個" & vbCrLf &
                $"製造原価：{result.CompletionCost:N2} 円" & vbCrLf &
                $"完成品移動平均原価：{result.UnitCost:N6} 円" & vbCrLf &
                $"WIP残高：{result.WipBalance:N2} 円"
            Me.Text = $"確定成功：累積 {result.QtyCompleted:N0}個 / WIP {result.WipBalance:N2}円"
            MessageBox.Show(Me, message, "製造完了確定", MessageBoxButtons.OK, MessageBoxIcon.Information)
            ' Reopen the dialog from the list to reload the saved order.
            ' Do not invoke unknown methods from a modified local frmWorkOrder.
            Me.Close()
        Catch ex As Exception
            If Not Me.IsDisposed AndAlso Not Me.Disposing Then
                Dim warning As String = If(committed,
                    "DBの確定は成功しています。再実行しないでください。",
                    If(callStarted, "確定結果をDBで確認してから再実行してください。通信切断時はCOMMIT済みの可能性があります。", "確定処理は開始していません。"))
                MessageBox.Show(Me, warning & vbCrLf & ex.Message, "製造完了確定", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            End If
        Finally
            If _completionCommitButton IsNot Nothing AndAlso Not _completionCommitButton.IsDisposed Then _completionCommitButton.Text = "製造完了確定"
            SetCompletionBusy(False)
        End Try
    End Sub

    Private Function TryGetCompletionTestQty(orderId As Integer, ByRef qty As Decimal, Optional commitMode As Boolean = False, Optional maxQty As Decimal = 2147483647D) As Boolean
        If maxQty < 1D Then Return False
        Using dlg As New Form With {
            .Text = If(commitMode, "今回の製造数量（確定）", "今回の製造数量（テスト専用）"),
            .StartPosition = FormStartPosition.CenterParent,
            .FormBorderStyle = FormBorderStyle.FixedDialog,
            .ClientSize = New Size(400, 155),
            .MaximizeBox = False,
            .MinimizeBox = False,
            .ShowInTaskbar = False
        }
            Dim lbl As New Label With {.Text = $"製造指図ID：{orderId} / 今回の完成数量", .AutoSize = True, .Location = New Point(16, 16)}
            Dim num As New NumericUpDown With {.Minimum = 1D, .Maximum = Math.Min(CDec(Integer.MaxValue), Decimal.Truncate(maxQty)), .Value = Math.Min(30D, Math.Min(CDec(Integer.MaxValue), Decimal.Truncate(maxQty))), .DecimalPlaces = 0, .ThousandsSeparator = True, .Location = New Point(16, 45), .Width = 360}
            Dim ok As New Button With {.Text = If(commitMode, "確認へ", "テスト実行"), .DialogResult = DialogResult.OK, .Location = New Point(156, 99), .Size = New Size(115, 32)}
            Dim cancel As New Button With {.Text = "キャンセル", .DialogResult = DialogResult.Cancel, .Location = New Point(280, 99), .Size = New Size(105, 32)}
            dlg.Controls.AddRange(New Control() {lbl, num, ok, cancel})
            dlg.AcceptButton = ok
            dlg.CancelButton = cancel
            If dlg.ShowDialog(Me) <> DialogResult.OK Then Return False
            qty = num.Value
            Return True
        End Using
    End Function
End Class
