Option Strict On
Option Explicit On
Imports System
Imports System.Drawing
Imports System.Threading.Tasks
Imports System.Windows.Forms

Partial Public Class frmWorkOrder
    Private Sub AddManualIssueButton(footer As FlowLayoutPanel)
        Dim btn As New Button With {.Name = "btnManualIssue", .Text = "手動材料払出", .Width = 160, .Height = 40}
        AddHandler btn.Click, AddressOf ManualIssue_Click
        footer.AutoScroll = True
        footer.Controls.Add(btn)
    End Sub

    Private Async Sub ManualIssue_Click(sender As Object, e As EventArgs)
        If _completionBusy Then Return
        Dim id As Integer = _woId
        If id <= 0 Then
            MessageBox.Show(Me, "保存済み製造指図を選択してください。")
            Return
        End If
        Dim btn = DirectCast(sender, Button)
        Dim commitStarted As Boolean = False
        SetCompletionBusy(True)
        btn.Enabled = False
        Try
            Dim svc As New ManualIssueService(_connStr)
            Dim state = Await Task.Run(Function() svc.GetState(id))
            If Me.IsDisposed OrElse Me.Disposing Then Return
            If _woId <> id Then Throw New InvalidOperationException("製造指図が変更されました。")
            If state.Status <> "RELEASED" AndAlso state.Status <> "IN_PROGRESS" Then Throw New InvalidOperationException("RELEASEDまたはIN_PROGRESSのみ払出可能です。")
            Dim maxQty As Decimal = Math.Min(CDec(Integer.MaxValue), Decimal.Truncate(state.Planned - state.Issued))
            If maxQty < 1D Then Throw New InvalidOperationException("未払出の数量がありません。")
            Dim qty As Decimal
            Using dlg As New Form With {.Text = "手動材料払出（完成品換算）", .StartPosition = FormStartPosition.CenterParent, .FormBorderStyle = FormBorderStyle.FixedDialog, .ClientSize = New Size(430, 155), .MaximizeBox = False, .MinimizeBox = False, .ShowInTaskbar = False}
                Dim lbl As New Label With {.Text = $"ID {id} / 払出済 {state.Issued:N0} / 未払出 {maxQty:N0} 個分", .AutoSize = True, .Location = New Point(15, 15)}
                Dim num As New NumericUpDown With {.Minimum = 1D, .Maximum = maxQty, .Value = Math.Min(50D, maxQty), .DecimalPlaces = 0, .Location = New Point(15, 45), .Width = 395}
                Dim ok As New Button With {.Text = "テスト実行", .DialogResult = DialogResult.OK, .Location = New Point(160, 100), .Size = New Size(120, 32)}
                Dim cancel As New Button With {.Text = "キャンセル", .DialogResult = DialogResult.Cancel, .Location = New Point(290, 100), .Size = New Size(120, 32)}
                dlg.Controls.AddRange(New Control() {lbl, num, ok, cancel})
                dlg.AcceptButton = ok
                dlg.CancelButton = cancel
                If dlg.ShowDialog(Me) <> DialogResult.OK Then Return
                qty = num.Value
            End Using
            btn.Text = "テスト中..."
            Dim preview = Await Task.Run(Function() svc.ExecuteIssue(id, qty, state.Issued, False))
            If Me.IsDisposed OrElse Me.Disposing Then Return
            If _woId <> id Then Throw New InvalidOperationException("製造指図が変更されました。")
            Dim summary = $"今回払出：{preview.Qty:N0} 個分" & vbCrLf & $"累積払出：{preview.Issued:N0} 個分" & vbCrLf & $"払出原価：{preview.Cost:N2} 円" & vbCrLf & $"WIP残高：{preview.Wip:N2} 円"
            If MessageBox.Show(Me, "テスト成功（ROLLBACK済み）" & vbCrLf & summary & vbCrLf & vbCrLf & "開発用DBで在庫差額・会計期間を確認済みの場合のみ、確定しますか？" & vbCrLf & "確定時に原価は再計算されます。", "手動材料払出", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) <> DialogResult.Yes Then Return
            If _woId <> id Then Throw New InvalidOperationException("製造指図が変更されました。")
            commitStarted = True
            btn.Text = "確定中..."
            Dim result = Await Task.Run(Function() svc.ExecuteIssue(id, qty, state.Issued, True))
            If Me.IsDisposed OrElse Me.Disposing Then Return
            MessageBox.Show(Me, "材料払出確定成功（COMMIT済み）" & vbCrLf & $"累積払出：{result.Issued:N0} 個分" & vbCrLf & $"払出原価：{result.Cost:N2} 円" & vbCrLf & $"WIP残高：{result.Wip:N2} 円", "手動材料払出")
            Me.Close()
        Catch ex As Exception
            If Not Me.IsDisposed AndAlso Not Me.Disposing Then
                MessageBox.Show(Me, If(commitStarted, "確定結果をDBで確認してから再実行してください。" & vbCrLf, "") & ex.Message, "材料払出エラー")
            End If
        Finally
            If Not btn.IsDisposed Then
                btn.Text = "手動材料払出"
                btn.Enabled = True
            End If
            SetCompletionBusy(False)
        End Try
    End Sub
End Class
