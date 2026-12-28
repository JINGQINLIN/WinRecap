using System;
using System.Linq;

namespace WinRecap
{
    // 主题色，软件和报告共用。七个颜色依次是：浅色主色、浅色辅色，和由浅到深的五级；深色模式的主色和辅色取第三、四级
    class Accent
    {
        public string Key; public string[] Name, Ramp;
        public static readonly Accent[] All = {
            new Accent { Key = "blue", Name = new[] { "蓝色", "Blue" }, Ramp = new[] { "#257DE0", "#9DC8F7", "#CCE3FD", "#84B9F3", "#338CED", "#1B64BE", "#0E3D7E" } },
            new Accent { Key = "green", Name = new[] { "绿色", "Green" }, Ramp = new[] { "#068F59", "#96D4B0", "#C9EAD5", "#79C99C", "#059E63", "#027A4B", "#004D2D" } },
            new Accent { Key = "purple", Name = new[] { "紫色", "Purple" }, Ramp = new[] { "#8464DA", "#C5BAF5", "#E1DBFC", "#B7A8F0", "#9172E8", "#6C4EB8", "#442E7A" } },
            new Accent { Key = "orange", Name = new[] { "橙色", "Orange" }, Ramp = new[] { "#C75902", "#F1B495", "#FAD8C7", "#EBA07A", "#DA6307", "#A34701", "#692B00" } },
            new Accent { Key = "rose", Name = new[] { "玫红", "Rose" }, Ramp = new[] { "#CD4570", "#F3AEBC", "#FBD5DC", "#EC99AC", "#DC557D", "#AC315A", "#711937" } } };
        public static Accent Of(Settings s) { string k = s.Get("accent", ""); return All.FirstOrDefault(a => a.Key == k) ?? All[0]; }
        public string Main(bool dark) { return Ramp[dark ? 4 : 0]; }
        public string Soft(bool dark) { return Ramp[dark ? 5 : 1]; }
        // 报告里带上全部配色，换主题色时旧报告也跟着变
        public static string Css() { return string.Join("\n", All.Select(a => ":root" + (a == All[0] ? "" : "[data-accent=" + a.Key + "]") + "{" + string.Concat(a.Ramp.Select((c, i) => "--a" + i + ":" + c.ToLowerInvariant() + ";")) + "}")); }
    }
}
