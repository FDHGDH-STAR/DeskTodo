using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace DeskTodo
{
    [DataContract]
    public class TodoItem
    {
        [DataMember(Order = 0)]
        public string Id { get; set; }

        [DataMember(Order = 1)]
        public string Title { get; set; }

        [DataMember(Order = 2)]
        public bool IsDaily { get; set; }

        // "yyyy-MM-dd" when completed today (for daily tasks); null when active.
        // Daily tasks auto-reappear whenever CompletedDate != today.
        [DataMember(Order = 3)]
        public string CompletedDate { get; set; }

        [DataMember(Order = 4)]
        public string CreatedDate { get; set; }
    }

    [DataContract]
    public class CompletedEntry
    {
        [DataMember(Order = 0)]
        public string Id { get; set; }

        [DataMember(Order = 1)]
        public string Title { get; set; }

        [DataMember(Order = 2)]
        public bool IsDaily { get; set; }

        [DataMember(Order = 3)]
        public string CompletedDate { get; set; }

        // Links back to the recurring TodoItem in Items so restoring today unchecks it cleanly.
        [DataMember(Order = 4)]
        public string SourceTaskId { get; set; }
    }

    [DataContract]
    public class WidgetSettings
    {
        [DataMember(Order = 0)]
        public double Left { get; set; }

        [DataMember(Order = 1)]
        public double Top { get; set; }

        [DataMember(Order = 2)]
        public double Width { get; set; }

        [DataMember(Order = 3)]
        public double Height { get; set; }

        [DataMember(Order = 4)]
        public bool HasSavedPosition { get; set; }

        [DataMember(Order = 5)]
        public bool IsLocked { get; set; }

        [DataMember(Order = 6)]
        public double BackgroundOpacity { get; set; }

        [DataMember(Order = 7)]
        public int SettingsVersion { get; set; }

        public WidgetSettings()
        {
            Width = 310;
            Height = 420;
            BackgroundOpacity = 0.20;
            SettingsVersion = 3;
        }
    }

    [DataContract]
    public class AppData
    {
        [DataMember(Order = 0)]
        public WidgetSettings Settings { get; set; }

        [DataMember(Order = 1)]
        public List<TodoItem> Items { get; set; }

        [DataMember(Order = 2)]
        public List<CompletedEntry> CompletedHistory { get; set; }

        public AppData()
        {
            Settings = new WidgetSettings();
            Items = new List<TodoItem>();
            CompletedHistory = new List<CompletedEntry>();
        }
    }

    public class TaskStore
    {
        private readonly string _filePath;
        public AppData Data { get; private set; }

        public string FilePath
        {
            get { return _filePath; }
        }

        public TaskStore(string customPath)
        {
            _filePath = string.IsNullOrEmpty(customPath) ? ResolveDefaultPath() : customPath;
            Data = LoadInternal();
            NormalizeData();
        }

        public static string TodayKey(DateTime now)
        {
            return now.ToString("yyyy-MM-dd");
        }

        private static string ResolveDefaultPath()
        {
            // Portable first: keep data beside DeskTodo.exe when writable.
            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            string portablePath = Path.Combine(exeDir, "desktodo-data.json");
            if (CanWriteToDirectory(exeDir))
            {
                return portablePath;
            }
            string appData = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "DeskTodo");
            Directory.CreateDirectory(appData);
            return Path.Combine(appData, "desktodo-data.json");
        }

        private static bool CanWriteToDirectory(string dir)
        {
            try
            {
                string probe = Path.Combine(dir, ".desktodo_write_probe_" + Guid.NewGuid().ToString("N"));
                File.WriteAllText(probe, "");
                File.Delete(probe);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private void NormalizeData()
        {
            if (Data.Settings == null) Data.Settings = new WidgetSettings();
            if (Data.Items == null) Data.Items = new List<TodoItem>();
            if (Data.CompletedHistory == null) Data.CompletedHistory = new List<CompletedEntry>();
            ClampSettings();
            MigrateLegacyCompletedItems();
        }

        private void ClampSettings()
        {
            if (Data.Settings.Width < 220 || Data.Settings.Width > 720) Data.Settings.Width = 310;
            if (Data.Settings.Height < 120 || Data.Settings.Height > 1200) Data.Settings.Height = 420;

            if (Data.Settings.SettingsVersion < 3)
            {
                Data.Settings.BackgroundOpacity = 0.20;
                Data.Settings.SettingsVersion = 3;
            }

            if (Data.Settings.BackgroundOpacity < 0.0 || Data.Settings.BackgroundOpacity > 0.85)
            {
                Data.Settings.BackgroundOpacity = 0.20;
            }
        }

        // Preserve any one-off completed items saved by older versions by moving them into CompletedHistory.
        private void MigrateLegacyCompletedItems()
        {
            bool changed = false;
            for (int i = Data.Items.Count - 1; i >= 0; i--)
            {
                TodoItem item = Data.Items[i];
                if (!item.IsDaily && !string.IsNullOrEmpty(item.CompletedDate))
                {
                    Data.CompletedHistory.Insert(0, new CompletedEntry
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        Title = item.Title,
                        IsDaily = false,
                        CompletedDate = item.CompletedDate,
                        SourceTaskId = item.Id
                    });
                    Data.Items.RemoveAt(i);
                    changed = true;
                }
            }
            if (changed)
            {
                Save();
            }
        }

        public void Reload()
        {
            Data = LoadInternal();
            NormalizeData();
        }

        public int ResetAllDailyTasks()
        {
            int count = 0;
            for (int i = 0; i < Data.Items.Count; i++)
            {
                TodoItem item = Data.Items[i];
                if (item.IsDaily && !string.IsNullOrEmpty(item.CompletedDate))
                {
                    string prevDate = item.CompletedDate;
                    item.CompletedDate = null;
                    count++;
                    RemoveHistoryForSourceOnDate(item.Id, prevDate);
                }
            }
            if (count > 0) Save();
            return count;
        }

        private void RemoveHistoryForSourceOnDate(string sourceId, string dateKey)
        {
            for (int i = Data.CompletedHistory.Count - 1; i >= 0; i--)
            {
                CompletedEntry entry = Data.CompletedHistory[i];
                if (entry.SourceTaskId == sourceId && entry.CompletedDate == dateKey)
                {
                    Data.CompletedHistory.RemoveAt(i);
                }
            }
        }

        private AppData LoadInternal()
        {
            if (!File.Exists(_filePath))
            {
                return new AppData();
            }

            try
            {
                byte[] bytes = File.ReadAllBytes(_filePath);
                if (bytes.Length == 0) return new AppData();
                using (var ms = new MemoryStream(bytes))
                {
                    var serializer = new DataContractJsonSerializer(typeof(AppData));
                    var loaded = serializer.ReadObject(ms) as AppData;
                    return loaded ?? new AppData();
                }
            }
            catch
            {
                try
                {
                    string backup = _filePath + ".bak-" + DateTime.Now.ToString("yyyyMMddHHmmss");
                    File.Copy(_filePath, backup, true);
                }
                catch { }
                return new AppData();
            }
        }

        public void Save()
        {
            string dir = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var serializer = new DataContractJsonSerializer(typeof(AppData));
            byte[] payload;
            using (var ms = new MemoryStream())
            {
                serializer.WriteObject(ms, Data);
                payload = ms.ToArray();
            }

            string tempPath = _filePath + ".tmp";
            File.WriteAllBytes(tempPath, payload);
            if (File.Exists(_filePath))
            {
                File.Replace(tempPath, _filePath, null);
            }
            else
            {
                File.Move(tempPath, _filePath);
            }
        }

        public TodoItem AddTask(string title, bool isDaily, DateTime now)
        {
            string clean = (title ?? "").Trim();
            if (clean.Length == 0) return null;

            var item = new TodoItem
            {
                Id = Guid.NewGuid().ToString("N"),
                Title = clean,
                IsDaily = isDaily,
                CompletedDate = null,
                CreatedDate = TodayKey(now)
            };
            Data.Items.Insert(0, item);
            Save();
            return item;
        }

        public bool CompleteTask(string id, DateTime now)
        {
            TodoItem item = FindById(id);
            if (item == null) return false;

            string today = TodayKey(now);
            Data.CompletedHistory.Insert(0, new CompletedEntry
            {
                Id = Guid.NewGuid().ToString("N"),
                Title = item.Title,
                IsDaily = item.IsDaily,
                CompletedDate = today,
                SourceTaskId = item.Id
            });

            if (item.IsDaily)
            {
                item.CompletedDate = today;
            }
            else
            {
                Data.Items.Remove(item);
            }

            Save();
            return true;
        }

        public bool RestoreCompletedEntry(string entryId, DateTime now)
        {
            CompletedEntry entry = null;
            for (int i = 0; i < Data.CompletedHistory.Count; i++)
            {
                if (Data.CompletedHistory[i].Id == entryId)
                {
                    entry = Data.CompletedHistory[i];
                    Data.CompletedHistory.RemoveAt(i);
                    break;
                }
            }
            if (entry == null) return false;

            TodoItem existing = !string.IsNullOrEmpty(entry.SourceTaskId) ? FindById(entry.SourceTaskId) : null;
            if (existing != null)
            {
                existing.CompletedDate = null;
            }
            else
            {
                Data.Items.Insert(0, new TodoItem
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Title = entry.Title,
                    IsDaily = entry.IsDaily,
                    CompletedDate = null,
                    CreatedDate = TodayKey(now)
                });
            }

            Save();
            return true;
        }

        public bool DeleteCompletedEntry(string entryId)
        {
            for (int i = 0; i < Data.CompletedHistory.Count; i++)
            {
                if (Data.CompletedHistory[i].Id == entryId)
                {
                    Data.CompletedHistory.RemoveAt(i);
                    Save();
                    return true;
                }
            }
            return false;
        }

        public int ClearCompletedHistory()
        {
            int count = Data.CompletedHistory.Count;
            if (count == 0) return 0;
            Data.CompletedHistory.Clear();
            Save();
            return count;
        }

        public bool ToggleDaily(string id)
        {
            TodoItem item = FindById(id);
            if (item == null) return false;
            item.IsDaily = !item.IsDaily;
            Save();
            return true;
        }

        public bool UpdateTitle(string id, string newTitle)
        {
            string clean = (newTitle ?? "").Trim();
            if (clean.Length == 0) return false;
            TodoItem item = FindById(id);
            if (item == null) return false;
            item.Title = clean;
            Save();
            return true;
        }

        public TodoItem DeleteTask(string id, out int removedIndex)
        {
            removedIndex = -1;
            for (int i = 0; i < Data.Items.Count; i++)
            {
                if (Data.Items[i].Id == id)
                {
                    TodoItem removed = Data.Items[i];
                    removedIndex = i;
                    Data.Items.RemoveAt(i);
                    Save();
                    return removed;
                }
            }
            return null;
        }

        // Daily tasks automatically become active again on a new day; completed history stays until user clears it.
        public bool PerformDailyMaintenance(DateTime now)
        {
            string today = TodayKey(now);
            bool changed = false;

            for (int i = Data.Items.Count - 1; i >= 0; i--)
            {
                TodoItem item = Data.Items[i];
                if (item.IsDaily && !string.IsNullOrEmpty(item.CompletedDate) && item.CompletedDate != today)
                {
                    item.CompletedDate = null;
                    changed = true;
                }
            }

            if (changed)
            {
                Save();
            }
            return changed;
        }

        public List<TodoItem> GetActiveTasks(DateTime now)
        {
            string today = TodayKey(now);
            var list = new List<TodoItem>();
            for (int i = 0; i < Data.Items.Count; i++)
            {
                TodoItem item = Data.Items[i];
                if (item.IsDaily)
                {
                    if (item.CompletedDate != today) list.Add(item);
                }
                else
                {
                    if (string.IsNullOrEmpty(item.CompletedDate)) list.Add(item);
                }
            }
            return list;
        }

        public List<CompletedEntry> GetCompletedHistory()
        {
            return new List<CompletedEntry>(Data.CompletedHistory);
        }

        public TodoItem FindById(string id)
        {
            for (int i = 0; i < Data.Items.Count; i++)
            {
                if (Data.Items[i].Id == id) return Data.Items[i];
            }
            return null;
        }
    }
}
