# 逆向分析目录说明

本目录只随公开仓库提交自编分析辅助脚本与说明。原始旧工具与由其直接导出的取证文件为第三方内容，保留在本地，不纳入 Git：

- `samples/`：旧工具 EXE 的本地副本；
- `il/`：用 ildasm 反汇编得到的 IL、资源及行号标注；
- `legacy_bat_utf8.txt`：旧批处理的本地解码文本。

## 复现方法

1. 使用 Windows SDK 的 ildasm 反汇编旧样本，并以 UTF-8 输出：`ildasm /nobar /utf8 /out=analysis\il\<name>.il analysis\samples\<name>.exe`。
2. 运行 `python -X utf8 analysis\annotate_il.py <name>` 将 `ldstr bytearray(...)` 还原为可读 Unicode 字符串，生成 `*.annotated.il` 与 `*.outline.txt`。
3. 运行 `python -X utf8 analysis\extract_ldstr.py analysis\il\<name>.annotated.il` 提取按方法分组的字符串线索。
4. 以 GB18030 解码旧批处理并保存为 `analysis/legacy_bat_utf8.txt`；仅转换为文本用于阅读，不执行。

分析结论及证据行号见 [REVERSE_ENGINEERING.md](../REVERSE_ENGINEERING.md)。哈希和大小记录在报告中，用于说明本次分析对象。
