# WWDialogue 使用说明

WWDialogue 给 Unity 游戏提供可触发的多人对话。你可以按角色组织初见、第二次、日常和剧情，逐句指定说话人、朝向、表情与声音。本文从空场景开始，最后接到项目自己的任务、跨场景和存档。

## 1. 安装和打开

1. 当前工程可以直接从第 2 步开始。接到其他项目时，将 `WWDialogue` 文件夹放在目标项目的 `Assets/Plugins` 下，保留目录与 `.meta`。Unity 会导入运行时、编辑器和默认对话框资源。
2. 等待编译完成，打开 **Tools → WWDialogue → 对话编辑器**。
3. 点击顶部 **新建数据库**，将 `.asset` 存进游戏自己的配置目录。角色和会话资产会放进数据库旁的 `<库名> Data` 文件夹。

本插件在 Unity `6000.3.26f1` 下开发。默认对话框使用 Unity 自带的 UI Toolkit。VContainer、WWFrame、WWSave 和具体的输入方案可由宿主项目自行选择。

## 2. 配第一段对话

1. 在左栏点 **新建**，在右栏将显示名称改为「主角」，再建一个「店主」。选中「店主」。
2. 在中栏上半区 **首次对话** 点 **新增**。选中该入口，在右栏把会话标题改成「问路」。确认 **点击** 已勾选，**完成次数上限** 为 `1`。
3. 在中栏下半区点 **添加台词**。每行的下拉框选说话人，下方输入正文。例如第一句选「主角」，填「请问仓库怎么走？」。第二句选「店主」，填「从门口右转。」。
4. 点台词行，右栏会显示本句演出。可以给店主的回答设置 **朝向 → 面向玩家**。点回上半区的入口时，右栏会切回选段规则。
5. 用一行上的 **插入** 在当前句后添加一行，用 **↑ / ↓** 排序。编辑会自动保存，窗口支持 Unity 的撤销。入口移除后，会话资产仍可供其他入口使用。

左栏决定在哪个角色的互动入口下面查找。每行可选库内任意角色，还可以选「旁白」。会话也可以从多个入口共用，修改共用会话会影响引用它的入口。角色名、会话名和行顺序都可以调整，已经在存档中使用的入口 ID 应保留。

## 3. 在空场景播起来

创建一个带相机的 3D 场景。让相机看得到店主，给店主一个可点击的 `Box Collider` 或 `Capsule Collider`。

| 场景物体 | 添加组件 | Inspector 要填的内容 |
| --- | --- | --- |
| `Dialogue` | `Dialogue Scene Controller` | `Database` 拖入刚建的库，`Player` 拖入下面的主角组件。 |
| `Player` | `Dialogue Actor` | `Character` 选「主角」。 |
| `Shopkeeper` | `Dialogue Actor` 和 `Dialogue Trigger Source` | `Character` 选「店主」。触发器的 `Controller` 指向 `Dialogue`，保持 `Click To Talk` 勾选。`Actor` 可以留空，由触发器从自己或父物体找角色组件。 |
| `Dialogue UI` | `Default Dialogue View` | `Controller` 指向 `Dialogue`。Unity 会附加 `UIDocument`。先将 `Source Asset` 留空，使用默认面板设置。 |

进入 Play Mode，点店主，看到主角逐字说出第一句。打字中点正文或继续按钮会立刻显示完整台词，下一次点击才推进。最后一句完整显示后点 **结束** 就记为完成。点 **关闭** 会取消当前会话，之后还能重播未完成的初见。

### 日志与快进

| 操作 | 默认行为 |
| --- | --- |
| 点对话框或继续按钮 | 打字中的台词立即显示完整，完整显示后推进到下一句。 |
| 按住 `Ctrl` | 快进当前会话，松开即停。 |
| 点 **日志** 或按 `L` | 打开只读日志，回看这次游戏中已完整显示的台词。打开时会暂停打字、推进和快进，对话结束后也可按 `L` 回看。 |

日志随共享 `DialogueService` 保留。切换场景并继续使用同一服务时，可以继续回看。读档或新游戏调用 `RestoreProgress()` 后会清空这次会话历史。日志可用于回看台词，无回滚操作。

默认 `L` 和 `Ctrl` 使用传统输入，适用于 `Input Manager (Old)` 或 `Both`。宿主也可关闭 **Use Built In Shortcuts**，用自己的输入系统在按键时调用视图的 `ToggleLog()`，在按下和松开快进键时调用 `SetFastForward(bool)`。继续对话的键（例如 `E`）接 `Continue()`，就会和按钮遵循同样的补全与翻页顺序。

- 内置世界点击走 Unity 的 `OnMouseDown`。快速起步可使用 `Active Input Handling` 的 `Input Manager (Old)` 或 `Both`，并把触发组件挂在被点击的碰撞体所在物体上。使用项目现成的输入、射线或按钮时，把互动连到 `DialogueTriggerSource.Interact()`；代码也可调用 `controller.Interact(actor)`。
- 项目需要限制互动距离时，由项目自己的输入逻辑先检查距离，再调用 `Interact`。场景角色对象优先取本次发起的 NPC。会话还涉及第三人时，把第三人的 `Dialogue Actor` 拖进场景控制器的 `Actors`。
- `Dialogue Actor` 的 `Voice Source`、`Sound Effect Source` 和 `Animator` 是可选项。语音和音效选 `AudioClip`。表情键对应 Animator 中同名的 `Trigger` 参数。朝向使用角色物体正前方和 Y 轴转向，Sprite 翻转等项目特有表现可以由宿主接管。
- 默认对话框可指定项目的 `Font`，例如导入的中文 `.ttf` 或 `.otf`。跨设备交付中文时，建议显式配置字体并随项目一起带上。

## 4. 靠近、事件和条件对话

### 靠近触发

1. 给店主的入口勾选 **靠近**。若这个入口专用于靠近，把 **点击** 取消勾选。
2. 在店主下面加触发区域。给区域加 `Box Collider`，勾 `Is Trigger`，把 `Dialogue Trigger Source` 挂在区域物体上，填写 `Controller`，勾 `Trigger On Approach`。区域只负责靠近时，可关闭它的 `Click To Talk`。
3. 给玩家配置碰撞体，并保证碰撞双方至少一方带 `Rigidbody`。手动移动测试时可给玩家用 `Is Kinematic` 的刚体。`Controller` 的 `Player` 要指向同一个玩家的 `Dialogue Actor`。2D 场景使用相应的 `Collider2D` 和 `Rigidbody2D`。
4. 进入区域时自动尝试播放。需要再次测试进入时，先离开区域再进入。

### 事件当场播与事件后再聊

| 想要的效果 | 编辑器设置 | 游戏调用 |
| --- | --- | --- |
| 拾取货箱时立刻说一句 | 左栏选 **公共剧情**，新增剧情入口，勾 **事件触发**，**触发事件键** 填 `parcel_found`。 | 拾取时调用 `controller.TriggerEvent("parcel_found")`，也可用触发组件的 `Event Key` 和 `TriggerEvent()` 接 UnityEvent。 |
| 交货后，下次找店主才说 | 选「店主」，新增 **事件后首次**，勾 **点击**，**前置事件键** 填 `parcel_returned`。 | 任务系统交货时记下 `parcel_returned`，下次点击时由对话服务查询这条状态。 |
| 达到指定好感度才说 | 选择 **好感度对象**，设置 **最低好感度**。 | 游戏的条件源返回该角色当前的好感值。 |

条件源是实现 `IDialogueConditions` 的脚本。下面的例子可以另存为 `ShopDialogueConditions.cs`，在游戏场景里挂到任意物体，把组件拖给场景控制器的 `Condition Source`，再给 `Shopkeeper` 拖入角色资产。真实项目可以把方法实现接到已有任务与好感系统。

```csharp
using UnityEngine;
using WWDialogue;

public sealed class ShopDialogueConditions : MonoBehaviour, IDialogueConditions
{
    [SerializeField] private DialogueCharacter _shopkeeper;
    private bool _parcelReturned;
    private int _affinity;

    public void ReturnParcel() => _parcelReturned = true;
    public void GiveGift() => _affinity += 1;

    public bool IsEventCompleted(string key) => key == "parcel_returned" && _parcelReturned;
    public int GetAffinity(DialogueCharacter character) => character == _shopkeeper ? _affinity : 0;
}
```

在同一入口同时填写前置事件和好感度时，**两项都满足**才会进入候选。系统先过滤触发方式、前置和次数，再选最高优先级；匹配到的同档日常按权重抽取。比如权重 `3` 和 `1`，两条都可用时概率是 `75%` 和 `25%`。

| 创建入口时的预设 | 默认优先级 | 默认完成次数上限 |
| --- | --- | --- |
| 剧情对话 | 500 | 不限 |
| 事件后首次 | 400 | 1 |
| 首次对话 | 300 | 1 |
| 第二次对话 | 200 | 1 |
| 日常随机 | 100 | 不限 |

`0` 表示不限次数。**第二次对话**的前置要选同一角色的首次入口；先建首次时，新增第二次会自动选上它。增加类似「任务完成且好感达标」的专属台词时，把它的优先级设在普通对话之上。初见、一次性任务回应等是否更优先，可以按自己的剧情顺序调整。

## 5. 跨场景和存档

把场景控制器当作当前场景的角色和 UI 接线。跨场景时，由游戏启动层持有同一个 `DialogueService`。可以在持久 GameObject 或 VContainer 的项目级作用域创建一次，把当前数据库和跨场景的条件源传给构造函数。每个新场景再做以下步骤。

1. 在该场景的 `Dialogue Scene Controller` 上配新的 `Player`、`Actors` 与视图。
2. 场景准备好之后、允许玩家触发之前，调用 `controller.UseService(sharedService)`。前一场景结束时可先调 `Cancel()`。卸载或禁用场景控制器时，它会取消由自己发起且仍在播放的会话。
3. 新场景的店主继续引用原来的角色资料。两个触发点用同一个入口时共享首次进度。要各记各的首次进度，可分别创建入口，并由两个触发点调用各自的 `PlayEntry(entryId, actor)`。

同一次游戏里，共用 `DialogueService` 就能保留完成次数。退出游戏后，要用项目自己的存档把数据落盘。用 `CaptureProgress()` 取出 `List<DialogueProgressRecord>`，和游戏的场景代号、任务及好感一起保存。读档时先校验档位与目标场景，恢复任务和好感，再调用 `RestoreProgress(...)`。等到目标场景完成角色绑定以后再开放触发。新游戏可以创建新的服务，或用 `RestoreProgress(null)` 清空已有服务的进度。

```csharp
// 存入游戏自己的存档数据，支持接入 WWSave。
save.DialogueProgress = sharedService.CaptureProgress();

// 读档后交给服务恢复，活动会话按取消结束。
sharedService.RestoreProgress(save.DialogueProgress);
```

## 6. 自定义 UI 和任务回调

通过场景控制器发起会话，可以同时使用角色绑定和演出。`Interact`、`TriggerEvent`、`PlayEntry` 都可能返回 `Started`（开始）、`Busy`（正在播其他会话）、`NoMatch`（条件未命中）或 `InvalidRequest`（参数或接线有误）。需要等待的剧情请求由游戏安排重试。

自定义视图可以订阅 `controller.Changed`。`controller.IsPresenting` 表示当前场景正在主持该会话，`controller.Service.CurrentLine` 给出要显示的台词。把播放推进与取消接到 `Advance()` 和 `Cancel()`。需要复用只读日志时，在完整显示一句后调用 `controller.Service.MarkCurrentLineDisplayed()`，从 `History` 读取已记录的说话人和台词。卸载视图时解除订阅。

```csharp
// 绑定一次，并在宿主销毁时解除订阅。
sharedService.Ended += OnDialogueEnded;

void OnDialogueEnded(DialogueEntry entry, DialogueEndReason reason)
{
    if (reason == DialogueEndReason.Completed && entry.Id == questIntroEntryId)
        StartQuest();
}
```

结束回调可以区分 `Completed` 和 `Cancelled`。正常读过最后一句才会增加入口完成次数。自己接 UI、角色和输入的项目也可以直接使用 `DialogueService` 的请求和进度接口。

## 7. 校验和排错

在编辑器顶部点 **校验与试算**，或从 Unity 菜单 **Tools → WWDialogue → 校验与试算** 打开。选好数据库后点 **检查整库**，可以检查重复 ID、空会话、丢失角色、缺少条件和循环前置。

要查「这次为什么没播」，选择触发对象和方式，填入模拟的已完成事件、好感或前置入口 ID，然后点 **试算匹配**。入口 ID 可以在三栏编辑器的入口属性里复制，试算将每个填入的 ID 视为完成过一次。试算展示最高优先级候选，随机日常显示各候选概率。

| 现象 | 先检查什么 |
| --- | --- |
| 点击没反应 | 相机是否看得到碰撞体，`Controller`、角色和数据库是否填好，入口是否勾选「点击」，是否已播满次数。走自己的输入时，确认按钮或射线接到了 `Interact()`。 |
| 靠近没反应 | 区域是否用触发碰撞体，玩家有无正确的刚体和 `Dialogue Actor`，控制器是否绑定了该玩家，入口是否勾选「靠近」。 |
| 任务或好感对话没出现 | `Condition Source` 是否实现了 `IDialogueConditions`，事件键和角色是否对应，是否被更高优先级的入口选中。 |
| 有文字，角色没转身或没声音 | 检查台词说话人、朝向目标的场景绑定，以及角色的 AudioSource、Animator 和台词资源。 |
| 场景换了又播初见 | 检查两个场景是否用了同一份服务或是否正确恢复了入口完成次数。还要确认上次确实走完最后一句。 |
| 按钮或文字看不到 | 查看 `Default Dialogue View` 的 Controller、UIDocument 的面板配置。中文缺字时指定可用的中文字体。 |

## 8. 迁到另一个项目

先复制插件目录，在空场景按第 1～3 节新配一段。需要把原游戏对话也带过去时，一并迁移数据库、同目录 `Data` 文件夹、台词引用的图片和声音、视图字体及它们的 `.meta`。任务条件脚本、角色对象、场景与存档接入由目标游戏配置。可以依次用一次初见、一次取消、一次换场景复播和一次存读档作为验收。
