using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Taskly.Models;
using Taskly.Views;

namespace Taskly.Services
{
    /// <summary>便签窗口生命周期 + 操作入口。UI 线程访问（同 DataStore 口径）。
    /// 一签一窗；关闭即销毁窗口（数据保留），再开重建。</summary>
    public sealed class NoteService
    {
        private readonly DataStore _data;
        private readonly Dictionary<Guid, NoteWindow> _windows = new Dictionary<Guid, NoteWindow>();

        public NoteService(DataStore data) => _data = data;

        /// <summary>列表内容变更（新建/删除/文本/标题）：侧栏内联分组推送刷新。</summary>
        public event Action? NotesChanged;

        public IReadOnlyList<Note> Notes => _data.Notes;
        internal int OpenCount => _windows.Count;

        public Note CreateNote()
        {
            var note = new Note();
            _data.Notes.Add(note);
            _data.SaveNotes(); // 结构性变更立即
            NotesChanged?.Invoke();
            OpenNote(note.Id);
            return note;
        }

        public void OpenNote(Guid id)
        {
            var note = _data.Notes.FirstOrDefault(n => n.Id == id);
            if (note == null) return;
            if (_windows.TryGetValue(id, out var existing))
            {
                existing.Activate();
                return;
            }
            var window = new NoteWindow(note, this);
            _windows[id] = window;
            window.Closed += (s, e) => _windows.Remove(id);
            window.Show(); // 非模态；Show 后进 ThemeService.Apply 遍历，自动随主题
            window.Activate();
        }

        public void DeleteNoteWithConfirm(Guid id, Window owner)
        {
            var note = _data.Notes.FirstOrDefault(n => n.Id == id);
            if (note == null) return;
            var result = MessageBox.Show(owner,
                $"确定删除便签「{note.DisplayTitle()}」吗？删除后无法恢复。", "删除便签",
                MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (result != MessageBoxResult.Yes) return;
            DeleteNote(id);
        }

        public void DeleteNote(Guid id)
        {
            var note = _data.Notes.FirstOrDefault(n => n.Id == id);
            if (note == null) return;
            if (_windows.TryGetValue(id, out var window)) window.Close();
            _data.Notes.Remove(note);
            _data.SaveNotes();
            NotesChanged?.Invoke();
        }

        /// <summary>演示切换/退出：关所有便签窗（OnClosing 把几何写回旧 note 对象）。</summary>
        public void CloseAll()
        {
            foreach (var window in _windows.Values.ToList()) window.Close();
            _windows.Clear();
        }

        internal void OnNoteTextChanged(Note note)
        {
            _data.RequestSaveNotes();
            NotesChanged?.Invoke();
        }
        internal void OnNoteGeometryChanged(Note note) => _data.RequestSaveNotes();
        internal void OnNoteTopmostChanged(Note note) => _data.SaveNotes();

        /// <summary>一键转任务：TaskEditDialog 预填（标题=首行、备注=其余行），勾选决定便签去留。</summary>
        public void ConvertToTask(Guid id)
        {
            var note = _data.Notes.FirstOrDefault(n => n.Id == id);
            if (note == null) return;
            var app = App.Current;
            // 主窗隐藏先恢复：模态 Owner 可见防沉底 + 保住既有 ModalOpen 守卫零改动
            if (!app.MainWindow.IsVisible) app.ShowMainWindow();
            if (!(app.MainWindow.DataContext is ViewModels.MainViewModel vm)) return;

            // 显式标题优先：标题=便签标题、备注=全文；无标题沿用首行规则
            var explicitTitle = note.Title?.Trim();
            string title;
            string? notes;
            if (explicitTitle != null && explicitTitle.Length > 0)
            {
                title = explicitTitle;
                notes = string.IsNullOrWhiteSpace(note.Text) ? null : note.Text;
            }
            else
            {
                var lines = note.Text.Split('\n');
                var firstIdx = Array.FindIndex(lines, l => l.Trim().Length > 0);
                title = firstIdx >= 0 ? lines[firstIdx].Trim() : string.Empty;
                var rest = firstIdx >= 0 ? string.Join("\n", lines.Skip(firstIdx + 1)).Trim() : null;
                notes = string.IsNullOrWhiteSpace(rest) ? null : rest;
            }
            var item = new TodoItem
            {
                Title = title,
                Notes = notes,
                // 格式随行：有标题取全文 RTF；无标题剥首行（该行已作标题），与纯文本口径镜像
                NotesRtf = explicitTitle != null && explicitTitle.Length > 0
                    ? note.Rtf
                    : FormatEditor.RtfAfterFirstLine(note.Rtf)
            };
            var dialog = new TaskEditDialog(item, _data.Categories, isNew: true, offerDeleteNote: true)
            {
                Owner = app.MainWindow
            };
            if (dialog.ShowDialog() != true || dialog.Result == null) return;
            vm.AddTaskFromNote(dialog.Result);
            if (dialog.DeleteNoteRequested) DeleteNote(id); // 勾选即明示，不二次确认
        }
    }
}
