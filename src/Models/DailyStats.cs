using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace BreakReminder.Models
{
    [DataContract]
    public class DayRecord
    {
        [DataMember]
        public string DateKey { get; set; }

        [DataMember]
        public int CompletedBreaks { get; set; }

        [DataMember]
        public int SkippedBreaks { get; set; }

        [DataMember]
        public int SnoozeCount { get; set; }

        [DataMember]
        public int ActiveWorkSeconds { get; set; }

        [DataMember]
        public int TotalRestSeconds { get; set; }

        public DayRecord()
        {
            DateKey = DateTime.Now.ToString("yyyy-MM-dd");
        }
    }

    [DataContract]
    public class StatsStore
    {
        [DataMember]
        public List<DayRecord> Days { get; set; }

        public StatsStore()
        {
            Days = new List<DayRecord>();
        }

        public static string GetStatsPath()
        {
            return Path.Combine(AppSettings.GetDataDirectory(), "stats.json");
        }

        public DayRecord GetOrCreateToday(DateTime now)
        {
            string key = now.ToString("yyyy-MM-dd");
            if (Days == null)
            {
                Days = new List<DayRecord>();
            }

            for (int i = 0; i < Days.Count; i++)
            {
                if (Days[i] != null && Days[i].DateKey == key)
                {
                    return Days[i];
                }
            }

            DayRecord record = new DayRecord();
            record.DateKey = key;
            Days.Add(record);
            PruneOldDays();
            return record;
        }

        public List<DayRecord> GetRecentDays(int count, DateTime now)
        {
            List<DayRecord> result = new List<DayRecord>();
            for (int i = count - 1; i >= 0; i--)
            {
                DateTime day = now.Date.AddDays(-i);
                string key = day.ToString("yyyy-MM-dd");
                DayRecord found = null;
                if (Days != null)
                {
                    for (int j = 0; j < Days.Count; j++)
                    {
                        if (Days[j] != null && Days[j].DateKey == key)
                        {
                            found = Days[j];
                            break;
                        }
                    }
                }
                if (found == null)
                {
                    found = new DayRecord();
                    found.DateKey = key;
                }
                result.Add(found);
            }
            return result;
        }

        private void PruneOldDays()
        {
            if (Days == null || Days.Count <= 30)
            {
                return;
            }
            Days.Sort(delegate(DayRecord a, DayRecord b)
            {
                return string.Compare(a.DateKey, b.DateKey, StringComparison.Ordinal);
            });
            while (Days.Count > 30)
            {
                Days.RemoveAt(0);
            }
        }

        public static StatsStore Load()
        {
            return LoadFrom(GetStatsPath());
        }

        public static StatsStore LoadFrom(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path, Encoding.UTF8);
                    if (!string.IsNullOrEmpty(json) && json[0] == '\uFEFF')
                    {
                        json = json.Substring(1);
                    }
                    byte[] bytes = new UTF8Encoding(false).GetBytes(json);
                    using (MemoryStream ms = new MemoryStream(bytes))
                    {
                        DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(StatsStore));
                        StatsStore store = ser.ReadObject(ms) as StatsStore;
                        if (store != null)
                        {
                            if (store.Days == null)
                            {
                                store.Days = new List<DayRecord>();
                            }
                            return store;
                        }
                    }
                }
            }
            catch
            {
                // Ignore corrupted stats file
            }

            return new StatsStore();
        }

        public void Save()
        {
            SaveTo(GetStatsPath());
        }

        public void SaveTo(string path)
        {
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(StatsStore));
                using (MemoryStream ms = new MemoryStream())
                {
                    ser.WriteObject(ms, this);
                    string tmpPath = path + ".tmp";
                    File.WriteAllBytes(tmpPath, ms.ToArray());
                    File.Copy(tmpPath, path, true);
                    try { File.Delete(tmpPath); } catch { }
                }
            }
            catch
            {
                // Non-fatal
            }
        }
    }
}
