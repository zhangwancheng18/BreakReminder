using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace BreakReminder.Models
{
    [DataContract]
    public class AppSettings
    {
        [DataMember]
        public int WorkMinutes { get; set; }

        [DataMember]
        public int BreakMinutes { get; set; }

        [DataMember]
        public int IdlePauseMinutes { get; set; }

        [DataMember]
        public int IdleResetMinutes { get; set; }

        [DataMember]
        public int SnoozeMinutes { get; set; }

        [DataMember]
        public bool SoundEnabled { get; set; }

        [DataMember]
        public bool AutoStart { get; set; }

        [DataMember]
        public bool AutoResetOnLock { get; set; }

        [DataMember]
        public bool FullscreenDnd { get; set; }

        [DataMember]
        public bool StartMinimized { get; set; }

        [DataMember]
        public string ThemeMode { get; set; }

        [DataMember]
        public string Language { get; set; }

        [DataMember]
        public int WebPort { get; set; }

        public AppSettings()
        {
            WorkMinutes = 30;
            BreakMinutes = 3;
            IdlePauseMinutes = 4;
            IdleResetMinutes = 8;
            SnoozeMinutes = 5;
            SoundEnabled = true;
            AutoStart = false;
            AutoResetOnLock = true;
            FullscreenDnd = false;
            StartMinimized = false;
            ThemeMode = "light";
            Language = "zh";
            WebPort = 8788;
        }

        public AppSettings Clone()
        {
            AppSettings copy = new AppSettings();
            copy.WorkMinutes = WorkMinutes;
            copy.BreakMinutes = BreakMinutes;
            copy.IdlePauseMinutes = IdlePauseMinutes;
            copy.IdleResetMinutes = IdleResetMinutes;
            copy.SnoozeMinutes = SnoozeMinutes;
            copy.SoundEnabled = SoundEnabled;
            copy.AutoStart = AutoStart;
            copy.AutoResetOnLock = AutoResetOnLock;
            copy.FullscreenDnd = FullscreenDnd;
            copy.StartMinimized = StartMinimized;
            copy.ThemeMode = ThemeMode;
            copy.Language = Language;
            copy.WebPort = WebPort;
            return copy;
        }

        public void Normalize()
        {
            if (WorkMinutes < 1) WorkMinutes = 1;
            if (WorkMinutes > 180) WorkMinutes = 180;

            if (BreakMinutes < 1) BreakMinutes = 1;
            if (BreakMinutes > 30) BreakMinutes = 30;

            if (IdlePauseMinutes < 0) IdlePauseMinutes = 0;
            if (IdlePauseMinutes > 60) IdlePauseMinutes = 60;

            if (IdleResetMinutes < 0) IdleResetMinutes = 0;
            if (IdleResetMinutes > 120) IdleResetMinutes = 120;
            if (IdleResetMinutes > 0 && IdlePauseMinutes > 0 && IdleResetMinutes < IdlePauseMinutes)
            {
                IdleResetMinutes = IdlePauseMinutes;
            }

            if (SnoozeMinutes < 1) SnoozeMinutes = 1;
            if (SnoozeMinutes > 30) SnoozeMinutes = 30;

            if (ThemeMode != "light" && ThemeMode != "dark")
            {
                ThemeMode = "light";
            }

            if (Language != "zh" && Language != "en")
            {
                Language = "zh";
            }

            if (WebPort < 1024 || WebPort > 65535)
            {
                WebPort = 8788;
            }
        }

        public static string GetDataDirectory()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string dir = Path.Combine(appData, "BreakReminder");
            if (!Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            return dir;
        }

        public static string GetConfigPath()
        {
            return Path.Combine(GetDataDirectory(), "config.json");
        }

        public static AppSettings Load()
        {
            return LoadFrom(GetConfigPath());
        }

        public static AppSettings LoadFrom(string path)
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
                        DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(AppSettings));
                        AppSettings loaded = ser.ReadObject(ms) as AppSettings;
                        if (loaded != null)
                        {
                            loaded.Normalize();
                            return loaded;
                        }
                    }
                }
            }
            catch
            {
                // Fall back to defaults on corrupted config
            }

            AppSettings defaults = new AppSettings();
            defaults.Normalize();
            return defaults;
        }

        public void Save()
        {
            SaveTo(GetConfigPath());
        }

        public void SaveTo(string path)
        {
            Normalize();
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(AppSettings));
            using (MemoryStream ms = new MemoryStream())
            {
                ser.WriteObject(ms, this);
                string tmpPath = path + ".tmp";
                File.WriteAllBytes(tmpPath, ms.ToArray());
                File.Copy(tmpPath, path, true);
                try { File.Delete(tmpPath); } catch { }
            }
        }
    }
}
