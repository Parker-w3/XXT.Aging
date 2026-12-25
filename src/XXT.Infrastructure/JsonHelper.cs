using Newtonsoft.Json;

namespace XXT.Infrastructure
{
    public static class JsonHelper
    {
        private static readonly JsonSerializerSettings Settings = new JsonSerializerSettings
        {
            NullValueHandling = NullValueHandling.Ignore,
            DateFormatString = "yyyy-MM-dd HH:mm:ss"
        };

        public static string ToJson(object value)
        {
            return JsonConvert.SerializeObject(value, Formatting.Indented, Settings);
        }

        public static T FromJson<T>(string json, T fallback = default(T))
        {
            if (string.IsNullOrWhiteSpace(json)) return fallback;
            try
            {
                return JsonConvert.DeserializeObject<T>(json);
            }
            catch
            {
                return fallback;
            }
        }
    }
}
