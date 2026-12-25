using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using DaonCad.Core;

namespace DaonCad.Civil.Survey
{
    /// <summary>측량 점 하나 (드론 점군, 토털스테이션, GNSS 공통)</summary>
    public struct SurveyPoint
    {
        public double X, Y, Z;
        /// <summary>점 이름/현황 코드 등 첫 문자 열</summary>
        public string Name;
        /// <summary>문자2 열</summary>
        public string Text2;
        /// <summary>심볼 코드 (코드별 심볼 블록 넣기)</summary>
        public string Code;
        /// <summary>LAS 분류 번호 (2 = 지면). 텍스트 자료는 -1</summary>
        public int Class;
    }

    public enum ColumnLayout
    {
        [Label("자동 인식")] Auto,
        [Label("X, Y (2열)")] XY,
        [Label("문자, X, Y (3열)")] NXY,
        [Label("X, Y, Z (3열)")] XYZ,
        [Label("문자, X, Y, Z (4열)")] NXYZ,
        [Label("문자, X, Y, Z, 문자2 (5열)")] NXYZT,
        [Label("번호, 코드, X, Y, Z (5열)")] NCodeXYZ,
    }

    public enum Delimiter
    {
        [Label("자동 인식")] Auto,
        [Label("쉼표 ( , )")] Comma,
        [Label("빈칸 / 탭")] Space,
        [Label("세미콜론 ( ; )")] Semicolon,
        [Label("사용자 지정")] Custom,
    }

    /// <summary>
    /// CSV/TXT/XYZ/PTS 등 글자로 된 좌표 목록을 읽는다.
    /// 열 구성은 머리글 이름(X, Easting, 북, 표고, 점명 …)이나 숫자 열 개수로 자동 판단한다.
    /// </summary>
    public sealed class TextPointReader
    {
        private readonly ColumnLayout _layout;
        private readonly Delimiter _delim;
        private readonly string _custom;
        private readonly bool _symbolColumn;

        /// <param name="symbolColumn">true면 좌표 열 다음 열을 심볼 코드로 읽는다</param>
        public TextPointReader(ColumnLayout layout, Delimiter delim, string custom, bool symbolColumn = false)
        {
            _layout = layout; _delim = delim; _custom = custom; _symbolColumn = symbolColumn;
        }

        /// <summary>읽은 줄 중 좌표로 해석하지 못한 줄 수</summary>
        public int Skipped { get; private set; }
        public string DetectedLayout { get; private set; }

        public IEnumerable<SurveyPoint> ReadFile(string path) => ReadRows(ReadLines(path).Select(Split));

        /// <summary>엑셀 범위 등 이미 칸으로 나뉜 자료</summary>
        public IEnumerable<SurveyPoint> ReadRows(IEnumerable<string[]> rows)
        {
            int[] map = null; // [문자, x, y, z, 문자2, 심볼코드] 열 번호 (-1 = 없음)
            foreach (var f in rows)
            {
                if (f.Length == 0 || f.All(string.IsNullOrWhiteSpace)) continue;
                if (map == null)
                {
                    map = HeaderMap(f);
                    if (map != null) { DetectedLayout = "머리글 이름"; continue; }
                    // 제목 줄 등 숫자가 두 개 미만인 줄로는 열 구성을 정하지 않는다
                    if (_layout == ColumnLayout.Auto && f.Count(c => Num(c).HasValue) < 2) { Skipped++; continue; }
                    map = LayoutMap(f);
                }
                if (!TryNum(f, map[1], out var x) || !TryNum(f, map[2], out var y)) { Skipped++; continue; }
                double z = 0;
                if (map[3] >= 0 && !TryNum(f, map[3], out z)) { Skipped++; continue; }
                yield return new SurveyPoint
                {
                    X = x, Y = y, Z = z,
                    Name = Cell(f, map[0]),
                    Text2 = Cell(f, map[4]),
                    Code = Cell(f, map[5]),
                    Class = -1,
                };
            }
        }

        private static double? Num(string s) =>
            double.TryParse(s.Trim().Trim('"'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : (double?)null;

        private static string Cell(string[] f, int i) =>
            i >= 0 && i < f.Length && !string.IsNullOrWhiteSpace(f[i]) ? f[i].Trim().Trim('"') : null;

        /// <summary>열 구성 + (설정했다면) 마지막 다음 열을 심볼 코드로</summary>
        private int[] WithSymbol(int[] m, string label)
        {
            DetectedLayout = label + (_symbolColumn ? ",심볼코드" : "");
            if (_symbolColumn) m[5] = m.Take(5).Max() + 1;
            return m;
        }

        private int[] LayoutMap(string[] f)
        {
            switch (_layout)
            {
                case ColumnLayout.XY: return WithSymbol(new[] { -1, 0, 1, -1, -1, -1 }, "X,Y");
                case ColumnLayout.NXY: return WithSymbol(new[] { 0, 1, 2, -1, -1, -1 }, "문자,X,Y");
                case ColumnLayout.XYZ: return WithSymbol(new[] { -1, 0, 1, 2, -1, -1 }, "X,Y,Z");
                case ColumnLayout.NXYZ: return WithSymbol(new[] { 0, 1, 2, 3, -1, -1 }, "문자,X,Y,Z");
                case ColumnLayout.NXYZT: return WithSymbol(new[] { 0, 1, 2, 3, 4, -1 }, "문자,X,Y,Z,문자2");
                case ColumnLayout.NCodeXYZ: DetectedLayout = "번호,코드,X,Y,Z"; return new[] { 0, 2, 3, 4, -1, 1 };
            }

            // 자동: 측량기 코드측량 형식 "번호, 코드, X, Y, Z" (코드가 2번째 열, 그 뒤 X·Y·Z 숫자 3열)
            if (_layout == ColumnLayout.Auto)
            {
                var n = f.Select(Num).ToArray();
                if (n.Length >= 5 && n[0].HasValue && Math.Abs(n[0].Value % 1) < 1e-9 && !n[1].HasValue && n[2].HasValue && n[3].HasValue && n[4].HasValue)
                { DetectedLayout = "번호,코드,X,Y,Z"; return new[] { 0, 2, 3, 4, -1, 1 }; }
            }

            // 자동: 앞 열이 숫자가 아니면 번호(점명)
            var nums = f.Select(Num).ToArray();
            int first = Array.FindIndex(nums, v => v.HasValue);
            int count = nums.Skip(Math.Max(first, 0)).TakeWhile(v => v.HasValue).Count();
            // 숫자 4열이고 첫 값이 정수면 "번호,X,Y,Z" (측량 성과의 흔한 형식).
            // 5열 이상(X,Y,Z,R,G,B 등)은 첫 값이 좌표보다 훨씬 작은 정수일 때만 번호로 본다.
            bool firstWhole = first == 0 && Math.Abs(nums[0].Value % 1) < 1e-9;
            bool nameFirst = first > 0
                || (firstWhole && count == 4)
                || (firstWhole && count >= 5 && Math.Abs(nums[0].Value) < 0.01 * Math.Abs(nums[1].Value));
            int xi = nameFirst ? Math.Max(first, 1) : first;
            int avail = nums.Skip(xi).TakeWhile(v => v.HasValue).Count();
            int zi = avail >= 3 ? xi + 2 : -1;
            int ci = zi >= 0 && zi + 1 < f.Length && !nums[zi + 1].HasValue && !_symbolColumn ? zi + 1 : -1;
            return WithSymbol(new[] { nameFirst ? 0 : -1, xi, xi + 1, zi, ci, -1 },
                (nameFirst ? "문자," : "") + (zi >= 0 ? "X,Y,Z" : "X,Y") + (ci >= 0 ? ",문자2" : ""));
        }

        /// <summary>첫 줄이 머리글이면 이름으로 열을 찾는다. 머리글이 아니면 null.</summary>
        private static int[] HeaderMap(string[] f)
        {
            if (f.Any(s => Num(s).HasValue)) return null;
            int Find(params string[] keys) => Array.FindIndex(f, s => keys.Any(k => string.Equals(s.Trim().Trim('"'), k, StringComparison.OrdinalIgnoreCase)));
            int x = Find("x", "east", "easting", "e", "동", "동거", "x좌표");
            int y = Find("y", "north", "northing", "n", "북", "북거", "y좌표");
            int z = Find("z", "elevation", "elev", "height", "h", "alt", "altitude", "표고", "높이", "el", "z좌표");
            if (x < 0 || y < 0) return null;
            int name = Find("name", "id", "pt", "point", "no", "번호", "점명", "점번호", "문자");
            int text2 = Find("desc", "description", "text2", "문자2", "속성", "비고");
            int code = Find("code", "symbol", "코드", "심볼");
            return new[] { name, x, y, z, text2, code };
        }

        private string[] Split(string line)
        {
            switch (_delim)
            {
                case Delimiter.Comma: return line.Split(',');
                case Delimiter.Semicolon: return line.Split(';');
                case Delimiter.Custom: return string.IsNullOrEmpty(_custom) ? new[] { line } : line.Split(new[] { _custom }, StringSplitOptions.None);
                case Delimiter.Space: return line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            }
            if (line.IndexOf(',') >= 0) return line.Split(',');
            if (line.IndexOf(';') >= 0) return line.Split(';');
            return line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        }

        private static bool TryNum(string[] f, int i, out double v)
        {
            v = 0;
            return i >= 0 && i < f.Length && double.TryParse(f[i].Trim().Trim('"'), NumberStyles.Float, CultureInfo.InvariantCulture, out v);
        }

        /// <summary>UTF-8이 아니면 한글 윈도우 인코딩(CP949)으로 읽는다</summary>
        private static IEnumerable<string> ReadLines(string path)
        {
            var enc = DetectEncoding(path);
            using (var r = new StreamReader(path, enc, detectEncodingFromByteOrderMarks: true, bufferSize: 1 << 16))
            {
                string line;
                while ((line = r.ReadLine()) != null) yield return line;
            }
        }

        private static Encoding DetectEncoding(string path)
        {
            var buf = new byte[64 * 1024];
            int n;
            using (var fs = File.OpenRead(path)) n = fs.Read(buf, 0, buf.Length);
            try
            {
                new UTF8Encoding(false, true).GetString(buf, 0, Math.Max(0, n - 4));
                return Encoding.UTF8;
            }
            catch (DecoderFallbackException)
            {
#if NET
                Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
#endif
                return Encoding.GetEncoding(949);
            }
        }
    }

    /// <summary>
    /// LAS 점군 (1.0~1.4, 점 형식 0~10). 압축된 LAZ는 읽지 않는다.
    /// 수억 점도 한 번에 메모리에 올리지 않고 한 점씩 흘려 보낸다.
    /// </summary>
    public sealed class LasReader
    {
        public long PointCount { get; private set; }
        public string Version { get; private set; }

        public IEnumerable<SurveyPoint> Read(string path)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20))
            using (var br = new BinaryReader(fs))
            {
                if (new string(br.ReadChars(4)) != "LASF")
                    throw new InvalidDataException("LAS 파일이 아닙니다.");

                fs.Position = 24;
                byte major = br.ReadByte(), minor = br.ReadByte();
                Version = $"{major}.{minor}";
                fs.Position = 96;
                uint dataOffset = br.ReadUInt32();
                fs.Position = 104;
                byte format = br.ReadByte();
                ushort recLen = br.ReadUInt16();
                uint legacyCount = br.ReadUInt32();
                fs.Position = 131;
                double sx = br.ReadDouble(), sy = br.ReadDouble(), sz = br.ReadDouble();
                double ox = br.ReadDouble(), oy = br.ReadDouble(), oz = br.ReadDouble();

                if ((format & 0x80) != 0 || (format & 0x40) != 0)
                    throw new InvalidDataException("압축된 LAZ 점군입니다. LAS로 변환해 주세요 (예: CloudCompare, LAStools).");

                long count = legacyCount;
                if (major == 1 && minor >= 4 && fs.Length > 255)
                {
                    fs.Position = 247;
                    ulong c64 = br.ReadUInt64();
                    if (c64 > 0) count = (long)c64;
                }
                PointCount = count;

                bool extended = format >= 6;
                fs.Position = dataOffset;
                var rec = new byte[recLen];
                for (long i = 0; i < count; i++)
                {
                    if (br.Read(rec, 0, recLen) < recLen) yield break;
                    int ix = BitConverter.ToInt32(rec, 0), iy = BitConverter.ToInt32(rec, 4), iz = BitConverter.ToInt32(rec, 8);
                    int cls = extended ? rec[16] : rec[15] & 0x1F;
                    yield return new SurveyPoint { X = ix * sx + ox, Y = iy * sy + oy, Z = iz * sz + oz, Class = cls };
                }
            }
        }
    }
}
