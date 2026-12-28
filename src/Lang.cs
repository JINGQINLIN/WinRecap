using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace WinRecap
{
    // 界面语言。没有选过时跟随系统：中文系统用中文，其余用英文。
    static class Lang
    {
        public static bool En;
        public static string Code { get { return En ? "en" : "zh"; } }
        public static string Sep { get { return En ? ", " : "、"; } }
        static string only; // 命令行 --lang 指定的语言，不写入设置
        public static void Only(string v) { only = v; En = v == "en"; }
        public static void Toggle(Settings s) { only = null; s.Set("lang", En ? "zh" : "en"); Load(s); }
        public static void Load(Settings s) { string v = only ?? s.Get("lang", ""); En = v == "" ? !CultureInfo.CurrentUICulture.Name.StartsWith("zh") : v == "en"; }
        public static string T(string zh, string en) { return En ? en : zh; }

        // 数据里固定用中文保存的名称，显示时再翻译，报告里也用这张表
        static readonly Dictionary<string, string> Terms = new Dictionary<string, string> {
            { "开发", "Development" }, { "浏览", "Browsing" }, { "沟通", "Communication" }, { "办公", "Office" }, { "创作", "Creative" }, { "影音", "Media" }, { "游戏", "Games" }, { "工具", "Utilities" }, { "其他", "Other" }, { "已隐藏", "Hidden" }, { "系统组件", "System components" },
            { "对话", "Chat" }, { "编程", "Coding" }, { "智能体", "Agent" }, { "本地模型", "Local models" }, { "应用", "App" }, { "命令行", "Command line" }, { "扩展", "Extension" },
            { "文档", "Documents" }, { "图片", "Images" }, { "音视频", "Audio and video" }, { "压缩包", "Archives" }, { "安装包", "Installers" },
            { "系统信息", "system information" }, { "电池报告", "battery report" }, { "电源事件", "power events" }, { "崩溃记录", "crash records" }, { "软件安装", "installed software" }, { "程序使用统计", "program statistics" }, { "下载与截图", "downloads and screenshots" }, { "系统更新", "system updates" },
            { "通义灵码", "Lingma" }, { "豆包", "Doubao" }, { "腾讯元宝", "Yuanbao" }, { "通义千问", "Qwen" }, { "文心一言", "ERNIE Bot" }, { "智谱清言", "ChatGLM" },
            { "微信", "WeChat" }, { "腾讯会议", "Tencent Meeting" }, { "网易云音乐", "NetEase Cloud Music" }, { "哔哩哔哩", "Bilibili" }, { "剪映专业版", "Jianying Pro" }, { "文件资源管理器", "File Explorer" }, { "星露谷物语", "Stardew Valley" }, { "星海旅人", "Starfarer" }, { "星海旅人.exe", "starfarer.exe" }, { "示例处理器 8 核", "Sample CPU, 8 cores" } };
        public static string Term(string zh) { string en; return En && zh != null && Terms.TryGetValue(zh, out en) ? en : zh; }
        public static string List(IEnumerable<string> zh) { return string.Join(Sep, zh.Select(Term)); }
        public static string Back(string name) { return Terms.Where(t => t.Value.ToLowerInvariant() == name.ToLowerInvariant()).Select(t => t.Key).FirstOrDefault() ?? name; }
        // 只带上这份报告用到的词，分享版因此不会混入程序名
        public static Dictionary<string, object> Used(string json) { return Terms.Where(t => json.Contains("\"" + t.Key + "\"")).ToDictionary(t => t.Key, t => (object)t.Value); }
    }
}
