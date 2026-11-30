Option Strict On
Option Explicit On

Imports System
Imports System.Threading.Tasks
Imports System.Windows.Forms

Partial Public Class frmWorkOrder
    Private Sub AddBackflushButton(footer As FlowLayoutPanel)
        Dim btn As New Button With {.Name = "btnBackflush", .Text = "バックフラッシュ製造完了", .Width = 210, .Height = 40}
        AddHandler btn.Click, AddressOf Backflush_Click
        footer.AutoScroll = True
        footer.Controls.Add(btn)
    End Sub

    Private Async Sub Backflush_Click(sender As Object, e As EventArgs)
        If _completionBusy Then Return
        Dim id As Integer = _woId
        If id <= 0 Then
            MessageBox.Show(Me, "保存済みの製造指図を選択してください。", "バックフラッシュ")
            Return
        End If
        Dim btn As Button = DirectCast(sender, Button)
        Dim commitStarted As Boolean = False
        Dim committed As Boolean = False
        SetCompletionBusy(True)
        btn.Enabled = False
        Try
            Dim svc As New BackflushService(_connStr)
            Dim state = Await Task.Run(Function() svc.GetState(id))
            If Me.IsDisposed OrElse Me.Disposing Then Return
            If _woId <> id Then Throw New InvalidOperationException("製造指図が変更されました。")
            If state.Status <> "RELEASED" AndAlso state.Status <> "IN_PROGRESS" Then Throw New InvalidOperationException("RELEASEDまたはIN_PROGRESSの製造指図のみ処理できます。")
            Dim maxQty As Decimal = Math.Min(CDec(Integer.MaxValue), Decimal.Truncate(state.PlannedQty - state.CompletedQty))
            If maxQty < 1D Then Throw New InvalidOperationException("未完成数量がありません。")
            Dim qty As Decimal
            ' Reuse the existing quantity dialog from frmWorkOrder.Completion.vb.
            If Not TryGetCompletionTestQty(id, qty, False, maxQty) Then Return
            If _woId <> id Then Throw New InvalidOperationException("製造指図が変更されました。")
            btn.Text = "テスト中..."
            Dim preview = Await Task.Run(Function() svc.ExecuteBackflush(id, qty, state.CompletedQty, False))
            If Me.IsDisposed OrElse Me.Disposing Then Return
            If _woId <> id Then Throw New InvalidOperationException("製造指図が変更されました。")
            Dim summary As String = FormatBackflushResult(preview)
            If MessageBox.Show(Me, "テスト成功（ROLLBACK済み）" & vbCrLf & summary & vbCrLf & vbCrLf & "原材料消費・完成品入庫・仕訳を確定しますか？" & vbCrLf & "開発用DBで在庫差額・会計期間を確認済みの場合のみ「はい」を選択してください。原価は確定時に再計算されます。", "バックフラッシュ確定", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) <> DialogResult.Yes Then Return
            If _woId <> id Then Throw New InvalidOperationException("製造指図が変更されました。")
            btn.Text = "確定中..."
            commitStarted = True
            Dim result = Await Task.Run(Function() svc.ExecuteBackflush(id, qty, state.CompletedQty, True))
            committed = True
            If Me.IsDisposed OrElse Me.Disposing Then Return
            MessageBox.Show(Me, "バックフラッシュ確定成功（COMMIT済み）" & vbCrLf & FormatBackflushResult(result), "バックフラッシュ", MessageBoxButtons.OK, MessageBoxIcon.Information)
            Me.Close()
        Catch ex As Exception
            If Not Me.IsDisposed AndAlso Not Me.Disposing Then
                Dim warning As String = If(committed, "DBの確定は成功しています。再実行しないでください。", If(commitStarted, "通信切断等では確定済みの場合があります。DBを確認するまで再実行しないでください。", "確定処理は開始していません。"))
                MessageBox.Show(Me, warning & vbCrLf & ex.Message, "バックフラッシュエラー", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            End If
        Finally
            If Not btn.IsDisposed Then
                btn.Text = "バックフラッシュ製造完了"
                btn.Enabled = True
            End If
            SetCompletionBusy(False)
        End Try
    End Sub

    Private Shared Function FormatBackflushResult(r As CompletionService.CompletionResult) As String
        Return $"製造指図ID：{r.WorkOrderId}" & vbCrLf & $"今回完成：{r.CompletionQty:N0} 個" & vbCrLf & $"累積完成：{r.QtyCompleted:N0} 個" & vbCrLf & $"製造原価：{r.CompletionCost:N2} 円" & vbCrLf & $"完成品移動平均原価：{r.UnitCost:N6} 円" & vbCrLf & $"WIP残高：{r.WipBalance:N2} 円"
    End Function
End Class
