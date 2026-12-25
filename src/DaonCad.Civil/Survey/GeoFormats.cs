using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml;

namespace DaonCad.Civil.Survey
{
    /// <summary>
    /// 픽셀 모서리 좌표 (c, r) → 지도 좌표. c는 오른쪽, r은 아래쪽으로 커진다.
    ///   x = A·c + B·r + C,  y = D·c + E·r + F
    /// </summary>
    public struct GeoAffine
    {
        public double A, B, C, D, E, F;

        public (double x, double y) Map(double c, double r) => (A * c + B * r + C, D * c + E * r + F);

        /// <summary>
        /// 월드 파일(.tfw .jgw .pgw .wld): 6줄 A D B E C F, (C, F)는 왼쪽 위 픽셀의 가운데.
        /// </summary>
        public static GeoAffine? FromWorldFile(string text)
        {
            var v = text.Split(new[] { '\r', '\n', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(s => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : double.NaN).ToArray();
            if (v.Length < 6 || v.Take(6).Any(double.IsNaN)) return null;
            var g = new GeoAffine { A = v[0], D = v[1], B = v[2], E = v[3] };
            // 픽셀 가운데 → 모서리
            g.C = v[4] - 0.5 * g.A - 0.5 * g.B;
            g.F = v[5] - 0.5 * g.D - 0.5 * g.E;
            return g;
        }

        /// <summary>이미지 파일 옆의 월드 파일 (a.tif → a.tfw, a.tifw, a.wld …)</summary>
        public static string FindWorldFile(string imagePath)
        {
            var ext = Path.GetExtension(imagePath).TrimStart('.').ToLowerInvariant();
            var cands = new List<string>();
            if (ext.Length >= 2) cands.Add(ext[0] + ext.Substring(ext.Length - 1) + "w"); // tif → tfw, jpg → jgw, png → pgw
            cands.Add(ext + "w");
            cands.Add("wld");
            foreach (var c in cands)
            {
                var p = Path.ChangeExtension(imagePath, c);
                if (File.Exists(p)) return p;
                var up = Path.ChangeExtension(imagePath, c.ToUpperInvariant());
                if (File.Exists(up)) return up;
            }
            return null;
        }
    }

    /// <summary>이미지 크기 (픽셀) — TIFF·PNG·JPEG·BMP 머리만 읽는다</summary>
    public static class ImageHeader
    {
        public static (int w, int h)? Size(string path)
        {
            using (var fs = File.OpenRead(path))
            {
                var head = new byte[Math.Min(fs.Length, 64 * 1024)];
                int got = 0;
                while (got < head.Length) { int k = fs.Read(head, got, head.Length - got); if (k <= 0) break; got += k; }
                return Size(head, path);
            }
        }

        public static (int w, int h)? Size(byte[] b, string path = null)
        {
            if (b.Length >= 24 && b[0] == 0x89 && b[1] == 'P' && b[2] == 'N' && b[3] == 'G')
                return (BE32(b, 16), BE32(b, 20));
            if (b.Length >= 26 && b[0] == 'B' && b[1] == 'M')
                return (BitConverter.ToInt32(b, 18), Math.Abs(BitConverter.ToInt32(b, 22)));
            if (b.Length >= 4 && b[0] == 0xFF && b[1] == 0xD8)
            {
                int i = 2;
                while (i + 9 < b.Length)
                {
                    if (b[i] != 0xFF) { i++; continue; }
                    int m = b[i + 1];
                    if (m >= 0xC0 && m <= 0xCF && m != 0xC4 && m != 0xC8 && m != 0xCC)
                        return ((b[i + 7] << 8) | b[i + 8], (b[i + 5] << 8) | b[i + 6]);
                    int len = (b[i + 2] << 8) | b[i + 3];
                    i += 2 + len;
                }
                return null;
            }
            if (path != null && b.Length >= 4 && (b[0] == 'I' && b[1] == 'I' || b[0] == 'M' && b[1] == 'M'))
            {
                try { var t = GeoTiff.Open(path); return (t.Width, t.Height); } catch (Exception) { return null; }
            }
            return null;
        }

        private static int BE32(byte[] b, int o) => (b[o] << 24) | (b[o + 1] << 16) | (b[o + 2] << 8) | b[o + 3];
    }

    /// <summary>
    /// GeoTIFF 읽기 (DEM·정사영상의 크기와 좌표, 한 밴드 값).
    /// 일반 TIFF / BigTIFF, 줄(strip)·타일, 압축 없음·LZW·Deflate·PackBits, 예측자 2·3, 정수·실수 표본.
    /// </summary>
    public sealed class GeoTiff
    {
        public int Width, Height, Bits = 8, Samples = 1, Compression = 1, Predictor = 1, SampleFormat = 1, Planar = 1;
        public int TileW, TileH, RowsPerStrip;
        public long[] Offsets, Counts;
        public double[] PixelScale, Tiepoint, Transform;
        public bool PixelIsPoint;
        public double? NoData;
        private string _path;
        private bool _le, _big;

        public static GeoTiff Open(string path)
        {
            using (var fs = File.OpenRead(path))
            {
                var t = Parse(fs);
                t._path = path;
                return t;
            }
        }

        public static GeoTiff Parse(Stream s)
        {
            var t = new GeoTiff();
            var br = new BinaryReader(s);
            var bo = br.ReadBytes(2);
            if (bo.Length < 2 || !(bo[0] == 'I' && bo[1] == 'I' || bo[0] == 'M' && bo[1] == 'M')) throw new InvalidDataException("TIFF 파일이 아닙니다.");
            t._le = bo[0] == 'I';
            int magic = t.U16(br);
            if (magic == 43) { t._big = true; t.U16(br); t.U16(br); }
            else if (magic != 42) throw new InvalidDataException("TIFF 파일이 아닙니다.");
            long ifd = t._big ? (long)t.U64(br) : t.U32(br);
            s.Position = ifd;
            long n = t._big ? (long)t.U64(br) : t.U16(br);
            for (long i = 0; i < n; i++)
            {
                int tag = t.U16(br), type = t.U16(br);
                long count = t._big ? (long)t.U64(br) : t.U32(br);
                long valuePos = s.Position;
                int size = TypeSize(type);
                int inline = t._big ? 8 : 4;
                long next = valuePos + inline;
                if (size * count > inline) s.Position = t._big ? (long)t.U64(br) : t.U32(br);
                var vals = t.ReadValues(br, type, count, tag);
                s.Position = next;
                switch (tag)
                {
                    case 256: t.Width = (int)vals.Item1[0]; break;
                    case 257: t.Height = (int)vals.Item1[0]; break;
                    case 258: t.Bits = (int)vals.Item1[0]; break;
                    case 259: t.Compression = (int)vals.Item1[0]; break;
                    case 273: case 324: t.Offsets = vals.Item1.Select(v => (long)v).ToArray(); break;
                    case 277: t.Samples = (int)vals.Item1[0]; break;
                    case 278: t.RowsPerStrip = (int)vals.Item1[0]; break;
                    case 279: case 325: t.Counts = vals.Item1.Select(v => (long)v).ToArray(); break;
                    case 284: t.Planar = (int)vals.Item1[0]; break;
                    case 317: t.Predictor = (int)vals.Item1[0]; break;
                    case 322: t.TileW = (int)vals.Item1[0]; break;
                    case 323: t.TileH = (int)vals.Item1[0]; break;
                    case 339: t.SampleFormat = (int)vals.Item1[0]; break;
                    case 33550: t.PixelScale = vals.Item1; break;
                    case 33922: t.Tiepoint = vals.Item1; break;
                    case 34264: t.Transform = vals.Item1; break;
                    case 34735:
                        // GeoKeyDirectory: 머리 4개 + (키, 위치, 개수, 값) 묶음. 1025 = GTRasterTypeGeoKey (2 = PixelIsPoint)
                        for (int k = 4; k + 3 < vals.Item1.Length; k += 4)
                            if ((int)vals.Item1[k] == 1025 && (int)vals.Item1[k + 1] == 0) t.PixelIsPoint = (int)vals.Item1[k + 3] == 2;
                        break;
                    case 42113:
                        if (double.TryParse(vals.Item2?.Trim('\0', ' '), NumberStyles.Float, CultureInfo.InvariantCulture, out var nd)) t.NoData = nd;
                        break;
                }
            }
            if (t.RowsPerStrip <= 0) t.RowsPerStrip = t.Height;
            return t;
        }

        /// <summary>픽셀 모서리 좌표 → 지도 좌표. 좌표 정보가 없으면 null.</summary>
        public GeoAffine? Affine()
        {
            if (Transform != null && Transform.Length >= 16)
                return Shift(new GeoAffine { A = Transform[0], B = Transform[1], C = Transform[3], D = Transform[4], E = Transform[5], F = Transform[7] });
            if (PixelScale != null && PixelScale.Length >= 2 && Tiepoint != null && Tiepoint.Length >= 6)
            {
                double sx = PixelScale[0], sy = PixelScale[1];
                return Shift(new GeoAffine { A = sx, B = 0, C = Tiepoint[3] - Tiepoint[0] * sx, D = 0, E = -sy, F = Tiepoint[4] + Tiepoint[1] * sy });
            }
            return null;
        }

        /// <summary>PixelIsPoint면 묶음점이 픽셀 가운데이므로 반 픽셀 당긴다</summary>
        private GeoAffine Shift(GeoAffine g)
        {
            if (!PixelIsPoint) return g;
            g.C -= 0.5 * g.A + 0.5 * g.B;
            g.F -= 0.5 * g.D + 0.5 * g.E;
            return g;
        }

        public bool Tiled => TileW > 0 && TileH > 0;

        /// <summary>
        /// 첫 밴드 값을 한 줄씩 (row, 값 배열). step 픽셀마다만 돌려준다.
        /// </summary>
        public IEnumerable<(int row, float[] values)> Rows(int step = 1)
        {
            if (Planar != 1 && Samples > 1) throw new InvalidDataException("밴드별 저장(PlanarConfiguration=2) 다중 밴드는 지원하지 않습니다.");
            if (Bits % 8 != 0) throw new InvalidDataException($"표본 {Bits}비트는 지원하지 않습니다.");
            step = Math.Max(1, step);
            using (var fs = File.OpenRead(_path))
            {
                if (!Tiled)
                {
                    int strips = (Height + RowsPerStrip - 1) / RowsPerStrip;
                    for (int si = 0; si < strips; si++)
                    {
                        int r0 = si * RowsPerStrip, rows = Math.Min(RowsPerStrip, Height - r0);
                        bool any = false;
                        for (int r = r0; r < r0 + rows; r++) if (r % step == 0) { any = true; break; }
                        if (!any) continue;
                        var data = Block(fs, si, Width, rows);
                        for (int r = r0; r < r0 + rows; r++)
                        {
                            if (r % step != 0) continue;
                            var line = new float[(Width + step - 1) / step];
                            for (int c = 0, k = 0; c < Width; c += step, k++) line[k] = Sample(data, ((r - r0) * Width + c) * Samples);
                            yield return (r, line);
                        }
                    }
                }
                else
                {
                    int tx = (Width + TileW - 1) / TileW, ty = (Height + TileH - 1) / TileH;
                    for (int j = 0; j < ty; j++)
                    {
                        var tiles = new byte[tx][];
                        for (int r = j * TileH; r < Math.Min(Height, (j + 1) * TileH); r++)
                        {
                            if (r % step != 0) continue;
                            var line = new float[(Width + step - 1) / step];
                            for (int c = 0, k = 0; c < Width; c += step, k++)
                            {
                                int i = c / TileW;
                                if (tiles[i] == null) tiles[i] = Block(fs, j * tx + i, TileW, TileH);
                                line[k] = Sample(tiles[i], ((r - j * TileH) * TileW + (c - i * TileW)) * Samples);
                            }
                            yield return (r, line);
                        }
                    }
                }
            }
        }

        private int Bps => Bits / 8;

        private byte[] Block(Stream fs, int index, int w, int h)
        {
            fs.Position = Offsets[index];
            var raw = new byte[Counts[index]];
            int got = 0;
            while (got < raw.Length) { int k = fs.Read(raw, got, raw.Length - got); if (k <= 0) break; got += k; }
            int expect = w * h * Samples * Bps;
            byte[] data;
            switch (Compression)
            {
                case 1: data = raw; break;
                case 5: data = Lzw(raw, expect); break;
                case 8: case 32946: data = Inflate(raw, expect); break;
                case 32773: data = PackBits(raw, expect); break;
                default: throw new InvalidDataException($"압축 방식 {Compression}는 지원하지 않습니다 (지원: 없음·LZW·Deflate·PackBits).");
            }
            if (data.Length < expect) Array.Resize(ref data, expect);
            if (Predictor == 2) Horizontal(data, w, h);
            else if (Predictor == 3) FloatPredictor(ref data, w, h);
            return data;
        }

        private float Sample(byte[] d, int i)
        {
            int o = i * Bps;
            if (o + Bps > d.Length) return float.NaN;
            if (_le != BitConverter.IsLittleEndian && Bps > 1 && !(Predictor == 3)) Array.Reverse(d, o, Bps); // 한 번만 뒤집도록 아래에서 복구
            float v;
            switch (SampleFormat)
            {
                case 3: v = Bps == 8 ? (float)BitConverter.ToDouble(d, o) : BitConverter.ToSingle(d, o); break;
                case 2: v = Bps == 1 ? (sbyte)d[o] : Bps == 2 ? BitConverter.ToInt16(d, o) : BitConverter.ToInt32(d, o); break;
                default: v = Bps == 1 ? d[o] : Bps == 2 ? BitConverter.ToUInt16(d, o) : BitConverter.ToUInt32(d, o); break;
            }
            if (_le != BitConverter.IsLittleEndian && Bps > 1 && !(Predictor == 3)) Array.Reverse(d, o, Bps);
            return v;
        }

        /// <summary>값이 없음(NoData)인지</summary>
        public bool IsNoData(float v) => float.IsNaN(v) || NoData.HasValue && Math.Abs(v - NoData.Value) < 1e-6 * Math.Max(1, Math.Abs(NoData.Value)) || v < -1e30;

        // ── 압축 풀기 ────────────────────────────────────────

        private void Horizontal(byte[] d, int w, int h)
        {
            int bps = Bps, stride = Samples;
            for (int r = 0; r < h; r++)
            {
                int row = r * w * stride;
                for (int c = 1; c < w; c++)
                    for (int s = 0; s < stride; s++)
                    {
                        int i = row + c * stride + s, p = i - stride;
                        if (bps == 1) d[i] = (byte)(d[i] + d[p]);
                        else if (bps == 2)
                        {
                            int a = Get16(d, i * 2), b = Get16(d, p * 2);
                            Put16(d, i * 2, (a + b) & 0xFFFF);
                        }
                        else if (bps == 4)
                        {
                            uint a = Get32(d, i * 4), b = Get32(d, p * 4);
                            Put32(d, i * 4, a + b);
                        }
                    }
            }
        }

        /// <summary>부동소수 예측자: 바이트 단위 차분 + 바이트 자리별 묶음 (항상 큰 자리 먼저)</summary>
        private void FloatPredictor(ref byte[] d, int w, int h)
        {
            int bps = Bps, rowBytes = w * Samples * bps;
            var outp = new byte[d.Length];
            for (int r = 0; r < h; r++)
            {
                int o = r * rowBytes;
                for (int i = 1; i < rowBytes; i++) d[o + i] = (byte)(d[o + i] + d[o + i - 1]);
                int n = w * Samples;
                for (int k = 0; k < n; k++)
                    for (int b = 0; b < bps; b++)
                    {
                        byte v = d[o + b * n + k];
                        // 큰 자리부터 저장돼 있다 → 기계 순서(리틀)로
                        int dst = o + k * bps + (BitConverter.IsLittleEndian ? bps - 1 - b : b);
                        outp[dst] = v;
                    }
            }
            d = outp;
        }

        private int Get16(byte[] d, int o) => _le ? d[o] | d[o + 1] << 8 : d[o] << 8 | d[o + 1];
        private void Put16(byte[] d, int o, int v) { if (_le) { d[o] = (byte)v; d[o + 1] = (byte)(v >> 8); } else { d[o] = (byte)(v >> 8); d[o + 1] = (byte)v; } }
        private uint Get32(byte[] d, int o) => _le ? (uint)(d[o] | d[o + 1] << 8 | d[o + 2] << 16 | d[o + 3] << 24) : (uint)(d[o] << 24 | d[o + 1] << 16 | d[o + 2] << 8 | d[o + 3]);
        private void Put32(byte[] d, int o, uint v)
        {
            if (_le) { d[o] = (byte)v; d[o + 1] = (byte)(v >> 8); d[o + 2] = (byte)(v >> 16); d[o + 3] = (byte)(v >> 24); }
            else { d[o] = (byte)(v >> 24); d[o + 1] = (byte)(v >> 16); d[o + 2] = (byte)(v >> 8); d[o + 3] = (byte)v; }
        }

        public static byte[] Inflate(byte[] raw, int expect)
        {
            int start = raw.Length > 2 && (raw[0] & 0x0F) == 8 && ((raw[0] << 8) | raw[1]) % 31 == 0 ? 2 : 0; // zlib 머리
            using (var ms = new MemoryStream(raw, start, raw.Length - start))
            using (var ds = new DeflateStream(ms, CompressionMode.Decompress))
            using (var o = new MemoryStream(Math.Max(16, expect)))
            {
                ds.CopyTo(o);
                return o.ToArray();
            }
        }

        public static byte[] PackBits(byte[] raw, int expect)
        {
            var o = new List<byte>(expect);
            int i = 0;
            while (i < raw.Length && o.Count < expect)
            {
                sbyte n = (sbyte)raw[i++];
                if (n >= 0) { for (int k = 0; k <= n && i < raw.Length; k++) o.Add(raw[i++]); }
                else if (n != -128 && i < raw.Length) { byte b = raw[i++]; for (int k = 0; k < 1 - n; k++) o.Add(b); }
            }
            return o.ToArray();
        }

        /// <summary>TIFF LZW (큰 자리 먼저, 9~12비트, 이른 코드 길이 변경)</summary>
        public static byte[] Lzw(byte[] raw, int expect)
        {
            var o = new MemoryStream(Math.Max(16, expect));
            var dict = new List<byte[]>(4096);
            void Reset() { dict.Clear(); for (int k = 0; k < 256; k++) dict.Add(new[] { (byte)k }); dict.Add(null); dict.Add(null); }
            Reset();
            int bitPos = 0, width = 9;
            byte[] prev = null;
            int Read()
            {
                int v = 0;
                for (int k = 0; k < width; k++)
                {
                    int byteIdx = bitPos >> 3;
                    if (byteIdx >= raw.Length) return 257;
                    v = (v << 1) | ((raw[byteIdx] >> (7 - (bitPos & 7))) & 1);
                    bitPos++;
                }
                return v;
            }
            while (true)
            {
                int code = Read();
                if (code == 257) break;
                if (code == 256) { Reset(); width = 9; prev = null; continue; }
                byte[] entry;
                if (code < dict.Count && dict[code] != null) entry = dict[code];
                else if (prev != null) { entry = new byte[prev.Length + 1]; Buffer.BlockCopy(prev, 0, entry, 0, prev.Length); entry[prev.Length] = prev[0]; }
                else break;
                o.Write(entry, 0, entry.Length);
                if (prev != null)
                {
                    var add = new byte[prev.Length + 1];
                    Buffer.BlockCopy(prev, 0, add, 0, prev.Length);
                    add[prev.Length] = entry[0];
                    dict.Add(add);
                }
                prev = entry;
                if (dict.Count + 1 >= (1 << width) && width < 12) width++;
            }
            return o.ToArray();
        }

        // ── 머리 읽기 ────────────────────────────────────────

        private static int TypeSize(int type)
        {
            switch (type)
            {
                case 1: case 2: case 6: case 7: return 1;
                case 3: case 8: return 2;
                case 4: case 9: case 11: case 13: return 4;
                case 5: case 10: case 12: case 16: case 17: case 18: return 8;
                default: return 1;
            }
        }

        private Tuple<double[], string> ReadValues(BinaryReader br, int type, long count, int tag)
        {
            if (type == 2) return Tuple.Create(new double[0], Encoding.ASCII.GetString(br.ReadBytes((int)count)));
            int n = (int)Math.Min(count, 1 << 22);
            var v = new double[n];
            for (int i = 0; i < n; i++)
            {
                switch (type)
                {
                    case 1: case 7: v[i] = br.ReadByte(); break;
                    case 6: v[i] = (sbyte)br.ReadByte(); break;
                    case 3: v[i] = U16(br); break;
                    case 8: v[i] = (short)U16(br); break;
                    case 4: case 13: v[i] = U32(br); break;
                    case 9: v[i] = (int)U32(br); break;
                    case 5: { double a = U32(br), b = U32(br); v[i] = b == 0 ? 0 : a / b; break; }
                    case 10: { double a = (int)U32(br), b = (int)U32(br); v[i] = b == 0 ? 0 : a / b; break; }
                    case 11: v[i] = BitConverter.ToSingle(Ord(br.ReadBytes(4)), 0); break;
                    case 12: v[i] = BitConverter.ToDouble(Ord(br.ReadBytes(8)), 0); break;
                    case 16: case 18: v[i] = U64(br); break;
                    case 17: v[i] = (long)U64(br); break;
                }
            }
            return Tuple.Create(v, (string)null);
        }

        private byte[] Ord(byte[] b) { if (_le != BitConverter.IsLittleEndian) Array.Reverse(b); return b; }
        private int U16(BinaryReader br) { var b = Ord(br.ReadBytes(2)); return BitConverter.ToUInt16(b, 0); }
        private uint U32(BinaryReader br) { var b = Ord(br.ReadBytes(4)); return BitConverter.ToUInt32(b, 0); }
        private ulong U64(BinaryReader br) { var b = Ord(br.ReadBytes(8)); return BitConverter.ToUInt64(b, 0); }
    }

    /// <summary>SHP 도형 하나 (부분마다 점 목록, Z가 없으면 0)</summary>
    public sealed class ShpShape
    {
        public int Type;
        public List<List<(double x, double y, double z)>> Parts = new List<List<(double, double, double)>>();
        public bool HasZ => Type == 11 || Type == 13 || Type == 15 || Type == 18;
        public bool IsPolygon => Type == 5 || Type == 15 || Type == 25;
        public bool IsPoint => Type == 1 || Type == 11 || Type == 21 || Type == 8 || Type == 18 || Type == 28;
    }

    /// <summary>
    /// ESRI Shapefile (.shp 도형 + .dbf 속성). 점·여러 점·선·면 (Z, M 포함). 속성 인코딩은 .cpg → 없으면 CP949.
    /// </summary>
    public static class Shapefile
    {
        public static List<ShpShape> ReadShp(Stream s)
        {
            var br = new BinaryReader(s);
            var list = new List<ShpShape>();
            if (BE(br.ReadBytes(4)) != 9994) throw new InvalidDataException("SHP 파일이 아닙니다.");
            s.Position = 100;
            while (s.Position + 8 <= s.Length)
            {
                br.ReadBytes(4); // 번호
                int len = BE(br.ReadBytes(4)) * 2;
                long end = s.Position + len;
                if (len < 4 || end > s.Length) break;
                var sh = new ShpShape { Type = br.ReadInt32() };
                switch (sh.Type)
                {
                    case 1: case 11: case 21:
                        {
                            double x = br.ReadDouble(), y = br.ReadDouble(), z = sh.Type == 11 ? br.ReadDouble() : 0;
                            sh.Parts.Add(new List<(double, double, double)> { (x, y, z) });
                            break;
                        }
                    case 8: case 18: case 28:
                        {
                            br.ReadBytes(32);
                            int n = br.ReadInt32();
                            var pts = Enumerable.Range(0, n).Select(_ => (br.ReadDouble(), br.ReadDouble())).ToList();
                            var z = sh.Type == 18 ? ReadZ(br, n) : null;
                            foreach (var (p, i) in pts.Select((p, i) => (p, i)))
                                sh.Parts.Add(new List<(double, double, double)> { (p.Item1, p.Item2, z?[i] ?? 0) });
                            break;
                        }
                    case 3: case 5: case 13: case 15: case 23: case 25:
                        {
                            br.ReadBytes(32);
                            int np = br.ReadInt32(), n = br.ReadInt32();
                            var parts = Enumerable.Range(0, np).Select(_ => br.ReadInt32()).ToArray();
                            var pts = Enumerable.Range(0, n).Select(_ => (br.ReadDouble(), br.ReadDouble())).ToList();
                            var z = sh.Type == 13 || sh.Type == 15 ? ReadZ(br, n) : null;
                            for (int k = 0; k < np; k++)
                            {
                                int a = parts[k], b = k + 1 < np ? parts[k + 1] : n;
                                var part = new List<(double, double, double)>();
                                for (int i = a; i < b; i++) part.Add((pts[i].Item1, pts[i].Item2, z?[i] ?? 0));
                                sh.Parts.Add(part);
                            }
                            break;
                        }
                }
                list.Add(sh);
                s.Position = end;
            }
            return list;
        }

        private static double[] ReadZ(BinaryReader br, int n)
        {
            br.ReadBytes(16);
            return Enumerable.Range(0, n).Select(_ => br.ReadDouble()).ToArray();
        }

        private static int BE(byte[] b) => (b[0] << 24) | (b[1] << 16) | (b[2] << 8) | b[3];

        /// <summary>DBF 속성 표: 필드 이름 목록 + 행마다 값</summary>
        public static (List<string> fields, List<string[]> rows) ReadDbf(Stream s, Encoding enc)
        {
            var br = new BinaryReader(s);
            var head = br.ReadBytes(32);
            int nrec = BitConverter.ToInt32(head, 4), hlen = BitConverter.ToInt16(head, 8), rlen = BitConverter.ToInt16(head, 10);
            var names = new List<string>();
            var lens = new List<int>();
            while (s.Position < hlen - 1)
            {
                var f = br.ReadBytes(32);
                if (f.Length < 32 || f[0] == 0x0D) break;
                int z = Array.IndexOf(f, (byte)0, 0, 11);
                names.Add(enc.GetString(f, 0, z < 0 ? 11 : z).Trim());
                lens.Add(f[16]);
            }
            s.Position = hlen;
            var rows = new List<string[]>();
            for (int r = 0; r < nrec; r++)
            {
                var rec = br.ReadBytes(rlen);
                if (rec.Length < rlen) break;
                var vals = new string[names.Count];
                int o = 1;
                for (int k = 0; k < names.Count; k++) { vals[k] = enc.GetString(rec, o, Math.Min(lens[k], rec.Length - o)).Trim(); o += lens[k]; }
                rows.Add(vals);
            }
            return (names, rows);
        }

        /// <summary>.cpg에 적힌 인코딩, 없으면 CP949</summary>
        public static Encoding DbfEncoding(string shpPath)
        {
            var cpg = Path.ChangeExtension(shpPath, ".cpg");
            string name = File.Exists(cpg) ? File.ReadAllText(cpg).Trim().ToUpperInvariant() : "";
            if (name.Contains("UTF")) return new UTF8Encoding(false);
#if NET
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
#endif
            try { return Encoding.GetEncoding(name.Length > 0 && int.TryParse(name.Replace("CP", ""), out var cp) ? cp : 949); }
            catch (Exception) { return Encoding.GetEncoding(949); }
        }
    }

    /// <summary>LandXML 지표면 하나 (점 번호 → 좌표, 삼각형)</summary>
    public sealed class LandXmlSurface
    {
        public string Name;
        public Dictionary<string, (double x, double y, double z)> Points = new Dictionary<string, (double, double, double)>();
        public List<(string a, string b, string c)> Faces = new List<(string, string, string)>();
    }

    public static class LandXml
    {
        /// <summary>
        /// &lt;Surface&gt;의 &lt;Pnts&gt;&lt;P id&gt;북 동 높이&lt;/P&gt;와 &lt;Faces&gt;&lt;F&gt;1 2 3&lt;/F&gt;를 읽는다.
        /// LandXML은 북(Y)·동(X) 순서이므로 x = 둘째 값, y = 첫째 값. 보이지 않는 면(i="1")은 뺀다.
        /// </summary>
        public static List<LandXmlSurface> Read(Stream s)
        {
            var list = new List<LandXmlSurface>();
            var set = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null, IgnoreComments = true };
            using (var r = XmlReader.Create(s, set))
            {
                LandXmlSurface cur = null;
                bool advance = true;
                // ReadElementContentAsString은 다음 노드로 넘어가므로 그때는 Read를 건너뛴다 (붙어 있는 <P>…</P><P> 놓치지 않게)
                while (advance ? r.Read() : !r.EOF)
                {
                    advance = true;
                    if (r.NodeType != XmlNodeType.Element) continue;
                    switch (r.LocalName)
                    {
                        case "Surface":
                            cur = new LandXmlSurface { Name = r.GetAttribute("name") ?? ("지표면" + (list.Count + 1)) };
                            list.Add(cur);
                            break;
                        case "P":
                            if (cur == null) break;
                            {
                                var id = r.GetAttribute("id");
                                var v = Nums(r.ReadElementContentAsString());
                                advance = false;
                                if (id != null && v.Length >= 2) cur.Points[id] = (v[1], v[0], v.Length > 2 ? v[2] : 0);
                            }
                            break;
                        case "F":
                            if (cur == null) break;
                            {
                                bool hidden = r.GetAttribute("i") == "1";
                                advance = false;
                                var t = r.ReadElementContentAsString().Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                                if (!hidden && t.Length >= 3) cur.Faces.Add((t[0], t[1], t[2]));
                            }
                            break;
                    }
                }
            }
            return list;
        }

        private static double[] Nums(string s) =>
            s.Split(new[] { ' ', '\t', '\r', '\n', ',' }, StringSplitOptions.RemoveEmptyEntries)
             .Select(t => double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : double.NaN)
             .Where(d => !double.IsNaN(d)).ToArray();
    }
}
