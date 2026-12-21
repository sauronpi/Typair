# AGENTS.md

## 用户级 Rules

开始任务前，按任务类型读取并遵循相应的用户级规则：

- 创建、修改或重构代码：`~/.agents/rules/code-implementation.md`
- 执行终端命令、编写命令示例或书写路径（含纯文档任务）：`~/.agents/rules/commands-and-paths.md`。本项目的 Markdown 相对链接目标须以 `./` 开头。

### C# 语言版本与特性

- 语言基线为 C# 15（`LangVersion` 为 `latest`，随 .NET 11 SDK）；未经用户明确要求不修改
