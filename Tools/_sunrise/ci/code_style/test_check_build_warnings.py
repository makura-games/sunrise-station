"""Проверяет разбор журнала сборки в check_build_warnings.py."""

import unittest

from check_build_warnings import find_warnings
from check_code_style import Finding


SYSTEM = "Content.Server/_Sunrise/Foo/FooSystem.cs"
MESSAGE = "'A.Old(int)' is obsolete: 'Use B [fast]'"


class CheckBuildWarningsTest(unittest.TestCase):
    def test_keeps_only_changed_lines(self) -> None:
        log = "\n".join([
            f"/home/runner/work/{SYSTEM}(10,5): warning CS0618: {MESSAGE} [/home/runner/work/Content.Server/Content.Server.csproj]",
            # MSBuild повторяет предупреждение в итоговой сводке.
            f"/home/runner/work/{SYSTEM}(10,5): warning CS0618: {MESSAGE} [/home/runner/work/Content.Server/Content.Server.csproj]",
            f"/home/runner/work/{SYSTEM}(11,5): warning CS0618: {MESSAGE} [/home/runner/work/Content.Server/Content.Server.csproj]",
            "/home/runner/work/RobustToolbox/Robust.Shared/A.cs(10,5): warning CS0618: x [/home/runner/work/A.csproj]",
            "/home/runner/work/Content.Server/Content.Server.csproj : warning NU1903: x [/home/runner/work/A.csproj]",
        ])
        self.assertEqual({Finding(SYSTEM, 10, "CS0618", MESSAGE, False)}, find_warnings(log, {SYSTEM: {9, 10}}))

    def test_reads_windows_log(self) -> None:
        path = SYSTEM.replace("/", "\\")
        log = f"  1:7>C:\\Git\\station\\{path}(10,5,10,9): warning RA0049: x [C:\\Git\\station\\A.csproj]\r\n"
        self.assertEqual({Finding(SYSTEM, 10, "RA0049", "x", False)}, find_warnings(log, {SYSTEM: {10}}))

    def test_splits_group_of_unused_usings(self) -> None:
        log = f"/home/runner/work/{SYSTEM}(2,1,4,30): warning IDE0005: Using directive is unnecessary. (https://example.com) [/home/runner/work/A.csproj]"
        found = find_warnings(log, {SYSTEM: {1, 3, 4, 5}})
        self.assertEqual([(3, "IDE0005"), (4, "IDE0005")], sorted((item.line, item.rule) for item in found))

    def test_other_warnings_belong_to_first_line(self) -> None:
        log = f"/home/runner/work/{SYSTEM}(2,1,4,30): warning CS0618: x [/home/runner/work/A.csproj]"
        self.assertEqual(set(), find_warnings(log, {SYSTEM: {3, 4}}))


if __name__ == "__main__":
    unittest.main()
