using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace DaonCad.Core
{
    /// <summary>
    /// 배포 에디션 구분 (3종 체계, 2026-11-16)
    /// </summary>
    public enum CadEdition
    {
        Developer,  // 개발자용(내부 전용): 전체 기능 + API 전체 오픈
        Staff,      // 직원배포용: 전체 기능 사용 가능
        Public      // 무료배포용: 기본 전체 잠금 🔒, edition.config 의 개방 목록(Unlock*=)만 사용 가능
    }

    /// <summary>
    /// 기능 잠금(자물쇠) 및 에디션 제어 엔진.
    /// 무료배포용(Public)은 모든 상위메뉴(탭)·하위메뉴(패널)·명령이 잠긴 상태가 기본이며,
    /// edition.config 의 아래 항목으로만 개방한다. (개방 목록 원천: bundle/free_unlock.config)
    ///   UnlockTab=   상위메뉴(탭) 이름 — 해당 탭의 모든 명령 개방
    ///   UnlockPanel= 하위메뉴(패널) 이름 — 해당 패널의 명령 개방
    ///   Unlock=      명령 코드 또는 ID — 개별 명령 개방
    ///   Lock=        명령 코드 또는 ID — 개방 목록보다 우선해 다시 잠금
    /// </summary>
    public static class LockManager
    {
        public static CadEdition CurrentEdition { get; set; } = CadEdition.Staff;

        private static readonly HashSet<string> _explicitLockedCommands = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> _unlockedCommands = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> _unlockedTabs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> _unlockedPanels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        static LockManager()
        {
            LoadLockConfiguration();
        }

        /// <summary>잠금이 적용되는 에디션인지 (무료배포용)</summary>
        public static bool IsRestricted => CurrentEdition == CadEdition.Public;

        public static void LoadLockConfiguration()
        {
            try
            {
                string asmDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                string configPath = Path.Combine(asmDir, "edition.config");
                if (File.Exists(configPath))
                    ApplyConfiguration(File.ReadAllLines(configPath));
            }
            catch
            {
                // 설정 파일을 읽지 못하면 기본값(Staff)으로 동작한다.
            }
        }

        /// <summary>edition.config 내용을 적용한다. (테스트에서도 사용)</summary>
        public static void ApplyConfiguration(IEnumerable<string> lines)
        {
            _explicitLockedCommands.Clear();
            _unlockedCommands.Clear();
            _unlockedTabs.Clear();
            _unlockedPanels.Clear();

            foreach (var line in lines)
            {
                var trimmed = (line ?? "").Trim();
                if (trimmed.Length == 0 || trimmed.StartsWith("#")) continue;
                int eq = trimmed.IndexOf('=');
                if (eq <= 0) continue;
                var key = trimmed.Substring(0, eq).Trim();
                var val = trimmed.Substring(eq + 1).Trim();

                if (key.Equals("Edition", StringComparison.OrdinalIgnoreCase))
                {
                    // 이전 블로그 연재용(Blog)·무료(Free) 표기는 무료배포용(Public)으로 통합한다.
                    if (val.Equals("Blog", StringComparison.OrdinalIgnoreCase) || val.Equals("Free", StringComparison.OrdinalIgnoreCase))
                        CurrentEdition = CadEdition.Public;
                    else if (Enum.TryParse<CadEdition>(val, true, out var ed))
                        CurrentEdition = ed;
                }
                else if (key.Equals("Unlock", StringComparison.OrdinalIgnoreCase)) AddAll(_unlockedCommands, val);
                else if (key.Equals("Lock", StringComparison.OrdinalIgnoreCase)) AddAll(_explicitLockedCommands, val);
                else if (key.Equals("UnlockTab", StringComparison.OrdinalIgnoreCase)) AddAll(_unlockedTabs, val);
                else if (key.Equals("UnlockPanel", StringComparison.OrdinalIgnoreCase)) AddAll(_unlockedPanels, val);
            }
        }

        private static void AddAll(HashSet<string> set, string csv)
        {
            foreach (var item in csv.Split(new[] { ',', ';', '|' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var t = CommandCatalog.ResolveId(item.Trim());
                if (t.Length > 0) set.Add(t);
            }
        }

        /// <summary>해당 명령어가 현재 에디션에서 잠겨 있는지 확인</summary>
        public static bool IsLocked(CommandInfo cmd)
        {
            if (!IsRestricted) return false;
            if (cmd == null) return true;
            if (_explicitLockedCommands.Contains(cmd.Code) || _explicitLockedCommands.Contains(CommandCatalog.ResolveId(cmd.Id))) return true;
            return !IsOpened(cmd);
        }

        /// <summary>명령 코드로 잠금 여부 확인 (리본 명령 문자열 등)</summary>
        public static bool IsLocked(string commandCode)
        {
            if (!IsRestricted) return false;
            var code = (commandCode ?? "").Trim();
            if (code.Length == 0) return true;
            if (_explicitLockedCommands.Contains(code)) return true;
            if (_unlockedCommands.Contains(code)) return false;
            var all = CommandCatalog.All;
            if (all == null) return true;
            // 같은 코드가 여러 패널에 중복 등록될 수 있으므로(예: COXY), 하나라도 개방되어 있으면 연다.
            return !all.Any(c => string.Equals(c.Code, code, StringComparison.OrdinalIgnoreCase) && IsOpened(c)
                                 && !_explicitLockedCommands.Contains(c.Id));
        }

        /// <summary>명령 코드가 다온CAD 기능 카탈로그에 있는 명령인지 (시스템 명령·팔레트 명령 제외)</summary>
        public static bool IsCatalogCommand(string commandCode)
        {
            var code = (commandCode ?? "").Trim();
            if (code.Length == 0) return false;
            var all = CommandCatalog.All;
            return all != null && all.Any(c => string.Equals(c.Code, code, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>상위메뉴(탭) 전체가 잠겼는지: 탭 안에 열린 명령이 하나도 없으면 잠김</summary>
        public static bool IsTabLocked(string tab)
        {
            if (!IsRestricted) return false;
            if (_unlockedTabs.Contains(tab ?? "")) return false;
            var all = CommandCatalog.All;
            return all == null || !all.Any(c => c.Tab == tab && !IsLocked(c));
        }

        /// <summary>하위메뉴(패널·그룹) 명령 묶음이 모두 잠겼는지</summary>
        public static bool AreAllLocked(IEnumerable<CommandInfo> cmds)
        {
            if (!IsRestricted) return false;
            return cmds == null || cmds.All(IsLocked);
        }

        /// <summary>작업 네비게이터(팔레트) 전체가 잠겼는지: 무료배포용에서 개방된 명령이 하나도 없으면 잠김</summary>
        public static bool IsNavigatorLocked
        {
            get
            {
                if (!IsRestricted) return false;
                var all = CommandCatalog.All;
                return all == null || !all.Any(c => !IsLocked(c));
            }
        }

        private static bool IsOpened(CommandInfo c) =>
            _unlockedCommands.Contains(c.Code) || _unlockedCommands.Contains(c.Id) ||
            _unlockedTabs.Contains(c.Tab) || _unlockedPanels.Contains(c.Panel);

        /// <summary>메뉴 이름 앞에 붙이는 자물쇠 표기</summary>
        public static string LockPrefix(bool locked) => locked ? "🔒 " : "";

        /// <summary>잠금 안내 메시지 반환</summary>
        public static string GetLockedMessage(string commandCode)
        {
            return string.Format(
                "🔒 [다온CAD 안내]\n\n" +
                "'{0}' 기능은 무료배포용에서 아직 개방되지 않았습니다.\n\n" +
                "차기 업데이트를 통해 순차적으로 잠금 해제될 예정입니다.\n" +
                "업데이트 소식 및 사용법은 다온 공식 블로그 및 유튜브 채널을 확인해 주세요!",
                commandCode);
        }
    }
}
