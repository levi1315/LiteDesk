using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DeskOrganizer
{
    public class TodoItem
    {
        public string Id { get; set; }
        public string Text { get; set; }
        public bool Done { get; set; }
        public long CreatedAt { get; set; }
        public long DoneAt { get; set; }
    }

    public class TodoStore
    {
        readonly string path;
        readonly Func<long> clock;
        readonly List<TodoItem> items;

        public event Action Changed;

        public TodoStore(string path, Func<long> clock)
        {
            this.path = path;
            this.clock = clock;
            items = JsonFile.Load(path, () => new List<TodoItem>());
            items.RemoveAll(i => i == null || string.IsNullOrEmpty(i.Id));
        }

        public static long Now() { return DateTime.UtcNow.Ticks; }

        public List<TodoItem> Items
        {
            get
            {
                return items.Where(i => !i.Done).OrderBy(i => i.CreatedAt)
                    .Concat(items.Where(i => i.Done).OrderBy(i => i.DoneAt))
                    .ToList();
            }
        }

        public TodoItem Add(string text)
        {
            if (text == null || text.Trim().Length == 0) return null;
            var item = new TodoItem { Id = Guid.NewGuid().ToString("N"), Text = text.Trim(), CreatedAt = clock() };
            items.Add(item);
            Commit();
            return item;
        }

        public void Toggle(string id)
        {
            var item = items.FirstOrDefault(i => i.Id == id);
            if (item == null) return;
            item.Done = !item.Done;
            item.DoneAt = item.Done ? clock() : 0;
            Commit();
        }

        public void Remove(string id)
        {
            if (items.RemoveAll(i => i.Id == id) > 0) Commit();
        }

        void Commit()
        {
            try { JsonFile.Save(path, items); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            var h = Changed;
            if (h != null) h();
        }
    }
}
