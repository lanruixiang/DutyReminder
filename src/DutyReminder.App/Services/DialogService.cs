using System.Windows;
using DutyReminder.App.Views;

namespace DutyReminder.App.Services;

/// <summary>统一的对话框服务（普通对话框尺寸偏小，这里使用自绘的大按钮对话框）。</summary>
public interface IDialogService
{
    void Alert(string title, string message);

    bool Confirm(string title, string message, string okText = "确定", string cancelText = "取消", bool danger = false);

    string? Prompt(string title, string message, string initialValue = "", string okText = "确定");
}

public sealed class DialogService : IDialogService
{
    public void Alert(string title, string message)
    {
        Show(title, message, "知道了", null, showInput: false, initialInput: null, danger: false);
    }

    public bool Confirm(string title, string message, string okText = "确定", string cancelText = "取消",
        bool danger = false)
        => Show(title, message, okText, cancelText, showInput: false, initialInput: null, danger: danger);

    public string? Prompt(string title, string message, string initialValue = "", string okText = "确定")
    {
        var dialog = Create(title, message, okText, "取消", showInput: true, initialValue, false);
        return dialog.ShowDialog() == true ? dialog.InputText : null;
    }

    private bool Show(string title, string message, string okText, string? cancelText, bool showInput,
        string? initialInput, bool danger)
        => Create(title, message, okText, cancelText, showInput, initialInput, danger).ShowDialog() == true;

    private static MessageDialog Create(string title, string message, string okText, string? cancelText,
        bool showInput, string? initialInput, bool danger)
    {
        var dialog = new MessageDialog(title, message, okText, cancelText, showInput, initialInput, danger);
        var owner = System.Windows.Application.Current?.MainWindow;
        if (owner is not null && owner.IsVisible && !ReferenceEquals(owner, dialog))
        {
            dialog.Owner = owner;
        }

        return dialog;
    }
}
