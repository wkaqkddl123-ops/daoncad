using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DaonCad.General.Vp;

namespace DaonCad.General.Fr
{
    /// <summary>
    /// 순수 기하 도곽 사각형 정보 (AutoCAD 종속성 없음)
    /// </summary>
    public struct FrameRect
    {
        public double MinX;
        public double MinY;
        public double MaxX;
        public double MaxY;
        public string Name;
        public int Index;

        public double Width => Math.Max(0.0, MaxX - MinX);
        public double Height => Math.Max(0.0, MaxY - MinY);
        public double CenterX => (MinX + MaxX) * 0.5;
        public double CenterY => (MinY + MaxY) * 0.5;

        public FrameRect(double minX, double minY, double maxX, double maxY, string name = "", int index = 0)
        {
            MinX = Math.Min(minX, maxX);
            MinY = Math.Min(minY, maxY);
            MaxX = Math.Max(minX, maxX);
            MaxY = Math.Max(minY, maxY);
            Name = name ?? "";
            Index = index;
        }

        public bool ContainsPoint(double x, double y, double tol = 1e-6)
        {
            return x >= MinX - tol && x <= MaxX + tol && y >= MinY - tol && y <= MaxY + tol;
        }

        public bool ContainsBox(double minX, double minY, double maxX, double maxY, double tol = 1e-6)
        {
            return minX >= MinX - tol && maxX <= MaxX + tol && minY >= MinY - tol && maxY <= MaxY + tol;
        }

        public bool IntersectsBox(double minX, double minY, double maxX, double maxY, double tol = 1e-6)
        {
            if (MaxX + tol < minX || MinX - tol > maxX) return false;
            if (MaxY + tol < minY || MinY - tol > maxY) return false;
            return true;
        }
    }

    /// <summary>
    /// 도면 분할 저장(DIVIDEDWG / FRSPLIT) 순수 계산 엔진
    /// </summary>
    public static class DivideDwgEngine
    {
        /// <summary>
        /// 도곽 사각형들을 지정한 정렬 기준(VpSortOrder)에 따라 정렬하고 인덱스를 1부터 재부여합니다.
        /// </summary>
        public static List<FrameRect> SortFrames(IList<FrameRect> frames, VpSortOrder order, double tol = 1.0)
        {
            if (frames == null || frames.Count == 0) return new List<FrameRect>();
            if (order == VpSortOrder.Picked)
            {
                var copy = new List<FrameRect>(frames.Count);
                for (int i = 0; i < frames.Count; i++)
                {
                    var f = frames[i];
                    f.Index = i + 1;
                    copy.Add(f);
                }
                return copy;
            }

            var keys = frames.Select(f => (minX: f.MinX, maxY: f.MaxY)).ToList();
            var sortedIndices = VpMath.Sort(keys, order, tol);

            var result = new List<FrameRect>(frames.Count);
            for (int i = 0; i < sortedIndices.Count; i++)
            {
                var f = frames[sortedIndices[i]];
                f.Index = i + 1;
                result.Add(f);
            }
            return result;
        }

        /// <summary>
        /// 분할 저장할 도면 파일명을 규칙에 따라 생성합니다.
        /// 형식 패턴: {drawing} = 원본 도면명, {index} = 순번(예: 01), {name} = 도곽명/도면번호
        /// </summary>
        public static string GenerateFileName(string drawingName, FrameRect frame, string formatPattern = "{drawing}_{index:D2}")
        {
            string baseDwg = string.IsNullOrWhiteSpace(drawingName) ? "Drawing" : Path.GetFileNameWithoutExtension(drawingName);
            string pattern = string.IsNullOrWhiteSpace(formatPattern) ? "{drawing}_{index:D2}" : formatPattern;

            string namePart = string.IsNullOrWhiteSpace(frame.Name) ? $"{frame.Index:D2}" : frame.Name.Trim();

            string fileName = pattern
                .Replace("{drawing}", baseDwg)
                .Replace("{index:D2}", frame.Index.ToString("D2"))
                .Replace("{index:D3}", frame.Index.ToString("D3"))
                .Replace("{index}", frame.Index.ToString())
                .Replace("{name}", namePart);

            var badChars = Path.GetInvalidFileNameChars();
            var clean = new string(fileName.Select(c => badChars.Contains(c) ? '_' : c).ToArray()).Trim();
            if (string.IsNullOrEmpty(clean)) clean = $"{baseDwg}_{frame.Index:D2}";
            return clean + ".dwg";
        }

        /// <summary>
        /// 중복 파일명이 발생하지 않도록 고유한 파일명 목록을 확정합니다.
        /// </summary>
        public static List<string> ResolveUniqueFileNames(IList<string> fileNames)
        {
            var result = new List<string>(fileNames.Count);
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var fn in fileNames)
            {
                string ext = Path.GetExtension(fn);
                string stem = Path.GetFileNameWithoutExtension(fn);
                string candidate = fn;
                int suffix = 1;

                while (set.Contains(candidate))
                {
                    candidate = $"{stem}_{suffix}{ext}";
                    suffix++;
                }

                set.Add(candidate);
                result.Add(candidate);
            }

            return result;
        }
    }
}
