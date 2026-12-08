using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Serialization;

namespace Taskly.Services
{
    /// <summary>JSON 读写工具：原子写入，损坏文件自动备份后以空数据启动。</summary>
    internal static class JsonStorage
    {
        private static readonly JsonSerializerSettings Settings = new JsonSerializerSettings
        {
            Formatting = Formatting.Indented,
            ContractResolver = new CamelCasePropertyNamesContractResolver(),
            NullValueHandling = NullValueHandling.Ignore,
            DateTimeZoneHandling = DateTimeZoneHandling.Local,
            Converters = { new StringEnumConverter() }
        };

        public static T Load<T>(string path, Func<T> fallback)
        {
            if (!File.Exists(path)) return fallback();
            try
            {
                var json = File.ReadAllText(path);
                var value = JsonConvert.DeserializeObject<T>(json, Settings);
                return value ?? fallback();
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException)
            {
                TryBackupCorrupt(path);
                return fallback();
            }
        }

        public static void Save<T>(string path, T value)
        {
            var tmp = path + ".tmp";
            try
            {
                File.WriteAllText(tmp, JsonConvert.SerializeObject(value, Settings));
                if (File.Exists(path)) File.Replace(tmp, path, null);
                else File.Move(tmp, path);
            }
            catch (IOException)
            {
                // 杀软/索引器瞬时占用：留给下次防抖保存重试
            }
        }

        private static void TryBackupCorrupt(string path)
        {
            try
            {
                var backup = path + ".corrupt-" + DateTime.Now.ToString("yyyyMMddHHmmss");
                File.Copy(path, backup, true);
            }
            catch (IOException)
            {
                // 备份失败不影响启动
            }
        }
    }
}
