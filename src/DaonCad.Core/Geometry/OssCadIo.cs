using System;
using System.IO;
using System.Linq;
using ACadSharp;
using ACadSharp.IO;

namespace DaonCad.Core.Oss
{
    /// <summary>도면 요약 정보(AutoCAD 없이 ACadSharp 로 읽은 결과).</summary>
    public sealed class DrawingSummary
    {
        public string Path;
        public string Version;
        public int Layers;
        public int Entities;
        public int ModelSpaceEntities;

        public override string ToString() =>
            $"v={Version} layers={Layers} entities={Entities} modelspace={ModelSpaceEntities}";
    }

    /// <summary>
    /// ACadSharp(MIT) 기반 DXF·DWG 입출력. AutoCAD 설치/실행 없이 동작하므로
    /// 배치 변환, 자동 테스트, 외부 도면 검수에 사용한다.
    /// </summary>
    public static class OssCadIo
    {
        public static CadDocument Read(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentNullException(nameof(path));
            if (!File.Exists(path)) throw new FileNotFoundException(path);
            var ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".dwg")
                return DwgReader.Read(path, new DwgReaderConfiguration(), null);
            if (ext == ".dxf")
                return DxfReader.Read(path, new DxfReaderConfiguration(), null);
            throw new NotSupportedException("지원하지 않는 도면 확장자: " + ext);
        }

        public static DrawingSummary ReadSummary(string path)
        {
            var doc = Read(path);
            return Summarize(path, doc);
        }

        public static DrawingSummary ToDwg(string sourcePath, string outPath)
        {
            var doc = Read(sourcePath);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath)));
            DwgWriter.Write(outPath, doc, new DwgWriterConfiguration(), null);
            return ReadSummary(outPath);
        }

        public static DrawingSummary ToDxf(string sourcePath, string outPath, bool binary = false)
        {
            var doc = Read(sourcePath);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath)));
            DxfWriter.Write(outPath, doc, binary, new DxfWriterConfiguration(), null);
            return ReadSummary(outPath);
        }

        private static DrawingSummary Summarize(string path, CadDocument doc)
        {
            var summary = new DrawingSummary
            {
                Path = path,
                Version = doc.Header != null ? doc.Header.Version.ToString() : "Unknown",
                Layers = doc.Layers != null ? doc.Layers.Count() : 0,
                Entities = doc.Entities != null ? doc.Entities.Count : 0
            };
            try
            {
                summary.ModelSpaceEntities = doc.ModelSpace != null && doc.ModelSpace.Entities != null
                    ? doc.ModelSpace.Entities.Count
                    : 0;
            }
            catch
            {
                summary.ModelSpaceEntities = 0;
            }
            return summary;
        }
    }
}
