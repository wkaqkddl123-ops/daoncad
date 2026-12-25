using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;

namespace DaonCad.Core
{
    /// <summary>설정 항목 표시: 설정창에 나올 이름, 묶음, 미리 정한 값 목록.</summary>
    [AttributeUsage(AttributeTargets.Property)]
    public sealed class SettingAttribute : Attribute
    {
        public string Label { get; }
        public string Group { get; }
        /// <summary>쉼표로 구분한 추천 값 (콤보 상자에 나온다, 직접 입력도 가능)</summary>
        public string Options { get; set; }
        /// <summary>마우스를 올리면 보이는 설명</summary>
        public string Tip { get; set; }
        /// <summary>설정창에서의 순서 (작을수록 위, 같으면 부모 클래스 것 먼저)</summary>
        public int Order { get; set; }
        /// <summary>열거형을 콤보 대신 라디오 버튼 목록으로</summary>
        public bool Radio { get; set; }
        /// <summary>0 = 왼쪽 칸, 1 = 오른쪽 칸</summary>
        public int Column { get; set; }
        /// <summary>오른쪽 칸의 탭 이름 (없으면 탭 위 공통 영역)</summary>
        public string Tab { get; set; }
        /// <summary>
        /// 다른 설정에 따라 켜고 끈다: "속성" (bool이 참일 때), "!속성" (거짓일 때), "속성=값1|값2" (열거형 값일 때).
        /// 쉼표로 여러 조건을 모두 만족해야 할 때.
        /// </summary>
        public string EnableIf { get; set; }
        /// <summary>오른쪽에 "도면에서 집어오기" 버튼 (레이어, 문자 스타일, 문자 높이)</summary>
        public PickKind Pick { get; set; }

        public SettingAttribute(string label, string group = "설정")
        {
            Label = label;
            Group = group;
        }
    }

    public enum PickKind { None, Layer, TextStyle, TextHeight, Color }

    /// <summary>열거형 값의 화면 이름</summary>
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class LabelAttribute : Attribute
    {
        public string Text { get; }
        public LabelAttribute(string text) { Text = text; }

        public static string Of(object enumValue)
        {
            var f = enumValue.GetType().GetField(enumValue.ToString());
            var a = f?.GetCustomAttribute<LabelAttribute>();
            return a?.Text ?? enumValue.ToString();
        }
    }

    /// <summary>
    /// 명령별 설정을 %APPDATA%\DaonCAD\settings\{이름}.ini 에 저장/복원한다.
    /// 환경 변수 DAONCAD_SETTINGS_DIR 이 있으면 그 폴더를 쓴다 (테스트용).
    /// </summary>
    public static class SettingsStore
    {
        public static string Folder
        {
            get
            {
                var env = Environment.GetEnvironmentVariable("DAONCAD_SETTINGS_DIR");
                return string.IsNullOrEmpty(env) ? Path.Combine(UserPrefs.Folder, "settings") : env;
            }
        }

        public static T Load<T>(string name) where T : new()
        {
            var obj = new T();
            var path = Path.Combine(Folder, name + ".ini");
            if (!File.Exists(path)) return obj;

            var props = typeof(T).GetProperties().Where(p => p.CanWrite).ToDictionary(p => p.Name);
            foreach (var line in File.ReadAllLines(path))
            {
                var i = line.IndexOf('=');
                if (i <= 0) continue;
                if (!props.TryGetValue(line.Substring(0, i).Trim(), out var p)) continue;
                try { p.SetValue(obj, Parse(line.Substring(i + 1), p.PropertyType)); }
                catch (FormatException) { }
                catch (ArgumentException) { }
            }
            return obj;
        }

        public static void Save<T>(string name, T obj)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                var lines = obj.GetType().GetProperties().Where(p => p.CanWrite && p.CanRead)
                    .Select(p => p.Name + "=" + Format(p.GetValue(obj)));
                File.WriteAllLines(Path.Combine(Folder, name + ".ini"), lines);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public static object Parse(string s, Type t)
        {
            s = s.Trim();
            if (t == typeof(string)) return s;
            if (t == typeof(double)) return double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
            if (t == typeof(int)) return int.Parse(s, NumberStyles.Integer, CultureInfo.InvariantCulture);
            if (t == typeof(bool)) return bool.Parse(s);
            if (t.IsEnum) return Enum.Parse(t, s);
            throw new ArgumentException("지원하지 않는 설정 형식: " + t.Name);
        }

        public static string Format(object v) =>
            v is double d ? d.ToString("R", CultureInfo.InvariantCulture)
            : v is IFormattable f ? f.ToString(null, CultureInfo.InvariantCulture)
            : v?.ToString() ?? "";

        /// <summary>[Setting]이 붙은 속성 목록 (부모 클래스 것 먼저, 그 안에서는 선언 순서)</summary>
        public static IEnumerable<(PropertyInfo prop, SettingAttribute attr)> Describe(Type t) =>
            t.GetProperties()
                .Select(p => (p, a: p.GetCustomAttribute<SettingAttribute>()))
                .Where(x => x.a != null)
                .OrderBy(x => x.a.Order)
                .ThenBy(x => Depth(x.p.DeclaringType))
                .ThenBy(x => x.p.MetadataToken);

        private static int Depth(Type t)
        {
            int d = 0;
            for (var b = t.BaseType; b != null; b = b.BaseType) d++;
            return d;
        }
    }
}
