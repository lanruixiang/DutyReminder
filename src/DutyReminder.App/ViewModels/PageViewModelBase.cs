using DutyReminder.App.Mvvm;
using DutyReminder.App.Services;
using DutyReminder.Core.Models;

namespace DutyReminder.App.ViewModels;

/// <summary>页面 ViewModel 基类：统一处理数据变化后的刷新。</summary>
public abstract class PageViewModelBase : ObservableObject, IDisposable
{
    private bool _refreshing;

    protected PageViewModelBase(AppState state, IDialogService dialogs)
    {
        State = state;
        Dialogs = dialogs;
        state.DataChanged += OnDataChangedInternal;
    }

    protected AppState State { get; }

    protected IDialogService Dialogs { get; }

    public AppData Data => State.Data;

    public virtual string Title => string.Empty;

    /// <summary>重新从数据源读取并刷新界面。</summary>
    public abstract void Refresh();

    /// <summary>切换到该页面时调用。</summary>
    public virtual void OnNavigatedTo()
    {
    }

    private void OnDataChangedInternal(object? sender, EventArgs e)
    {
        if (_refreshing)
        {
            return;
        }

        _refreshing = true;
        try
        {
            Refresh();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("刷新页面失败：" + ex);
        }
        finally
        {
            _refreshing = false;
        }
    }

    /// <summary>数据已修改：通知界面刷新并自动保存。</summary>
    protected void Save()
    {
        State.MarkDirty();
    }

    public virtual void Dispose()
    {
        State.DataChanged -= OnDataChangedInternal;
    }
}
