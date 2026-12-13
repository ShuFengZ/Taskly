using System;
using System.Windows;
using System.Windows.Input;
using Taskly.Models;
using Taskly.Services;

namespace Taskly.ViewModels
{
    /// <summary>侧栏便签弹层快照行：弹层每次打开重建（拉模型），无需 INPC。
    /// 命令闭包直调 NoteService，不跨 Popup 树 RelativeSource。</summary>
    public sealed class NoteRow
    {
        public Guid Id { get; }
        public string Title { get; }
        public string ToolTipText { get; }
        public ICommand OpenCommand { get; }
        public ICommand DeleteCommand { get; }

        public NoteRow(Note note, NoteService service)
        {
            Id = note.Id;
            Title = note.DisplayTitle();
            ToolTipText = Title + "\n更新于 " + note.UpdatedAt.ToString("M/d HH:mm", System.Globalization.CultureInfo.InvariantCulture);
            OpenCommand = new RelayCommand(_ => service.OpenNote(Id));
            DeleteCommand = new RelayCommand(_ =>
                service.DeleteNoteWithConfirm(Id, Application.Current.MainWindow));
        }
    }
}
