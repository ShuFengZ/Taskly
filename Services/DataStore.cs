using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Threading;
using Taskly.Models;

namespace Taskly.Services
{
    /// <summary>数据门面：只在 UI 线程访问。任务变更防抖保存，分类/设置/提醒标记立即保存。</summary>
    public sealed class DataStore
    {
        private readonly DispatcherTimer _saveTimer;
        private readonly DispatcherTimer _notesSaveTimer;

        public string DataDirectory { get; }
        public List<TodoItem> Tasks { get; private set; } = new List<TodoItem>();
        public List<Category> Categories { get; private set; } = new List<Category>();
        public List<Note> Notes { get; private set; } = new List<Note>();
        public AppSettings Settings { get; private set; } = new AppSettings();

        private string TasksPath => Path.Combine(DataDirectory, "tasks.json");
        private string CategoriesPath => Path.Combine(DataDirectory, "categories.json");
        private string SettingsPath => Path.Combine(DataDirectory, "settings.json");
        private string NotesPath => Path.Combine(DataDirectory, "notes.json");

        /// <summary>真实数据目录（默认）。</summary>
        public static string RealDirectory => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Taskly");
        /// <summary>演示沙盒目录：与真实数据隔离，演示怎么改都不碰真实文件。</summary>
        public static string DemoDirectory => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TasklyDemo");

        public DataStore(string? dataDirectory = null)
        {
            DataDirectory = dataDirectory ?? RealDirectory;
            _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
            _saveTimer.Tick += (s, e) =>
            {
                _saveTimer.Stop();
                SaveTasks();
            };
            // 便签独立防抖：击键不连带重写 tasks.json，两文件互不重置防抖窗口
            _notesSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
            _notesSaveTimer.Tick += (s, e) =>
            {
                _notesSaveTimer.Stop();
                SaveNotes();
            };
        }

        public void Load()
        {
            Directory.CreateDirectory(DataDirectory);
            Tasks = JsonStorage.Load(TasksPath, () => new List<TodoItem>());
            Notes = JsonStorage.Load(NotesPath, () => new List<Note>());
            Settings = JsonStorage.Load(SettingsPath, () => new AppSettings());

            // 只有"文件不存在"才种子默认分类；文件损坏走备份+空列表，不复活默认分类
            if (File.Exists(CategoriesPath))
            {
                Categories = JsonStorage.Load(CategoriesPath, () => new List<Category>());
            }
            else
            {
                Categories = new List<Category>
                {
                    new Category { Name = "工作", SortOrder = 0 },
                    new Category { Name = "生活", SortOrder = 1 },
                    new Category { Name = "学习", SortOrder = 2 }
                };
                SaveCategories();
            }
        }

        /// <summary>任务增删改后调用，800ms 防抖落盘。</summary>
        public void RequestSaveTasks()
        {
            _saveTimer.Stop();
            _saveTimer.Start();
        }

        public void SaveTasks() => JsonStorage.Save(TasksPath, Tasks);
        public void SaveCategories() => JsonStorage.Save(CategoriesPath, Categories);
        public void SaveSettings() => JsonStorage.Save(SettingsPath, Settings);
        public void SaveNotes() => JsonStorage.Save(NotesPath, Notes);

        /// <summary>便签文本/窗口几何变更后调用，800ms 防抖落盘；新建/删除/置顶走 SaveNotes 立即。</summary>
        public void RequestSaveNotes()
        {
            _notesSaveTimer.Stop();
            _notesSaveTimer.Start();
        }

        /// <summary>退出/注销时同步落盘。</summary>
        public void Flush()
        {
            _saveTimer.Stop();
            _notesSaveTimer.Stop();
            SaveTasks();
            SaveNotes();
        }
    }
}
