# WWWeb — 独立通用的游戏内浏览器与站点目录插件

## 职责边界

- **只负责**：管理站点目录（`WebSiteCatalog`：主页、网页、别名、链接、新闻）、浏览器会话导航历史栈（`WebBrowserSession`：前进/后退/滚动记忆、`Navigated` 与 `SignalEmitted` 事件）、页面条件准入（`IWebExternalContext`）以及自定义 `WebPageView` 生命周期宿主（`WebBrowserSurface`）。
- **不负责**：具体游戏站点业务（例如社交站、匿名版、下载商店或文件系统操作，这些以业务 `WebPageView` Prefab 形式留在 `Assets/_Project`）。

## 核心扩展口

- **`IWebExternalContext`**：可选注入到 `WebBrowserSession`，用于评估页面/新闻的 `RequiredConditionKey`（如天数、剧情里程碑）及接收页面访问信号 `OnVisitSignalKey`。
- **`IWebExternalKeyProvider` / `WebExternalKeyRegistry`**：编辑器自动发现扩展口，允许外部项目注入合法的条件 Key 与信号 Key 参与静态校验。

## 编辑器与测试

- **编辑器入口**：`WW/Web/站点编辑器`，或双击任意 `WebSiteCatalog` 资产。
- **单元测试**：`Assets/Plugins/WWWeb/Tests/Editor`（`WWWeb.Tests.Editor`）。
