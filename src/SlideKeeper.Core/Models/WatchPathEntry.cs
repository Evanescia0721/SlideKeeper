// 定义目录监听配置项模型（预留给阶段2 FileSystemWatcher 消费）
using System.Runtime.Serialization;

namespace SlideKeeper.Core.Models
{
    [DataContract]
    public class WatchPathEntry
    {
        [DataMember(Order = 1)]
        public string Path { get; set; }

        // 阶段2据此决定是否开启 FileSystemWatcher.IncludeSubdirectories，并配合 32KB 缓冲与 Error 断线重连
        [DataMember(Order = 2)]
        public bool IncludeSubdirectories { get; set; }

        public WatchPathEntry()
        {
            Path = string.Empty;
        }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            Path = string.Empty;
            IncludeSubdirectories = false;
        }

        [OnDeserialized]
        private void OnDeserialized(StreamingContext context)
        {
            if (Path == null)
            {
                Path = string.Empty;
            }
        }
    }
}
