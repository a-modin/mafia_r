using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Driving
{
    // Only the catalogue lives in memory. The original slot keeps its existing
    // PlayerPrefs key so old saves and the editor recovery command still work.
    internal sealed class CityLibrary
    {
        internal const string Original = "original";

        [Serializable]
        internal sealed class Entry
        {
            public string id, name;
        }

        [Serializable]
        sealed class Index
        {
            public string active = Original;
            public List<Entry> cities = new() { new Entry { id = Original, name = "Первый город" } };
        }

        readonly Index index;
        readonly string key, directory;
        string IndexKey => key + ".Cities";
        internal IReadOnlyList<Entry> Cities => index.cities;
        internal string Active => index.active;
        internal Entry Find(string id) => index.cities.Find(c => c.id == id);

        internal CityLibrary(string key, string directory)
        {
            this.key = key;
            this.directory = directory;
            index = PlayerPrefs.HasKey(IndexKey) ? JsonUtility.FromJson<Index>(PlayerPrefs.GetString(IndexKey)) : new Index();
            if (index?.cities == null || index.cities.Exists(c => c == null || string.IsNullOrWhiteSpace(c.name) ||
                c.id != Original && !Guid.TryParseExact(c.id, "N", out _)) || Find(Active) == null)
                throw new ArgumentException("Повреждён список городов");
        }

        string FileFor(string id)
        {
            if (Find(id) == null) throw new ArgumentException("Город не найден");
            return Path.Combine(directory, id + ".json");
        }

        internal string Read(string id, bool bundled = false)
        {
            var path = FileFor(id);
            return id == Original ? CourtyardObjectEditor.CityJson(key, bundled) : File.ReadAllText(path);
        }

        internal void Write(string id, string json)
        {
            var path = FileFor(id);
            if (id == Original) PlayerPrefs.SetString(key, json);
            else
            {
                Directory.CreateDirectory(directory);
                File.WriteAllText(path + ".tmp", json);
                if (File.Exists(path)) File.Replace(path + ".tmp", path, null);
                else File.Move(path + ".tmp", path);
            }
        }

        void Commit()
        {
            PlayerPrefs.SetString(IndexKey, JsonUtility.ToJson(index));
            PlayerPrefs.Save();
        }

        string CheckedName(string name, string except = null)
        {
            name = name.Trim();
            if (name.Length == 0) throw new ArgumentException("Введи название города");
            if (index.cities.Exists(c => c.id != except && string.Equals(c.name, name, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("Такой город уже есть");
            return name;
        }

        internal Entry Create(string name)
        {
            var entry = new Entry { id = Guid.NewGuid().ToString("N"), name = CheckedName(name) };
            index.cities.Add(entry);
            try
            {
                Write(entry.id, CourtyardObjectEditor.EmptyCity());
                Commit();
                return entry;
            }
            catch { index.cities.Remove(entry); throw; }
        }

        internal void Rename(Entry entry, string name)
        {
            entry.name = CheckedName(name, entry.id);
            Commit();
        }

        internal void Select(string id)
        {
            if (Find(id) == null) throw new ArgumentException("Город не найден");
            index.active = id;
            Commit();
        }

        internal void Delete(Entry entry)
        {
            if (entry.id == Active) throw new ArgumentException("Сначала открой другой город");
            var path = FileFor(entry.id);
            if (entry.id == Original) PlayerPrefs.DeleteKey(key);
            else File.Delete(path);
            index.cities.Remove(entry);
            Commit();
        }
    }
}
