# Unity 版：协作与前置准备

从 2026-11-28 到 12-20，23 天，三个人、三台电脑。这个目录不是 Unity 工程，是**建工程前必须先落地的配置和规则**。

## 先明确三件事

**第一，Unity 版是主方案，网页版不删，当备份。**
`zhixing-mvp` 已经能跑（四案例、四等级、工单），它同时是 Unity 的假数据来源。12 月 2 日 Unity 门槛没过，立刻切回网页版，不丢人。

**第二，Unity 只做“看板 + 任务流程”，不做物理和角色。**
一局 3 分钟：巡检 4 个轴箱 → 运行诊断 → 选处置 → 结算评分。3D 场景用基础几何体拼，不导外部模型。

**第三，只有吴宣改场景。**
`.unity` 和 `.prefab` 文件一旦两个人同时改，git 合并不了，只能二选一。这是 Unity 协作的第一铁律。

## 一局游戏长什么样

| 阶段 | 玩家做什么 | 界面 | 数据 |
| --- | --- | --- | --- |
| 简报 | 看任务：这列车今天要出库 | 弹出任务卡 | 无 |
| 巡检 | 点 4 个轴箱，看振动/温度，标记可疑 | 轴箱高亮 + 小面板 | cases.json |
| 诊断 | 对可疑轴箱点“运行诊断” | 类别、置信度、三张图 | cases.json |
| 决策 | 选处置：复测 / 计划修 / 立即扣修 | 工单预览 | score.json |
| 结算 | 看四项得分和评级 | 结算面板 | score.json |

评分权重放在 `score.json` 里，涂李康改数值不用改代码：
诊断正确性 40、预警及时性 30、工单完整性 20、耗时 10。

## 23 天时间表

| 日期 | 吴宣（Unity 主程） | 刘晨（数据 + 模型） | 涂李康（规则 + 材料） |
| --- | --- | --- | --- |
| 11/28 六 | 装 Unity、建工程、配 Git、打包空场景 | 装 Unity（备份机）、核对 JSON 契约 | 评分表与规则 JSON 草案 |
| 11/29 日 | TMP 中文字体、主场景骨架、4 个轴箱 | 导出 cases.json 与图片 | 任务文案与评分表 v1 |
| 11/30 一 | 点击选中 + 等级变色 | 写 C# Data 层与 CaseLoader | 三步任务文案 |
| 12/01 二 | UI Canvas、右侧面板 | JSON 加载联调 | score.json |
| **12/02 三** | **门槛：打出 exe，能开、能点、能读 JSON** | 同上 | 同上 |
| 12/03 四 | 诊断面板（类别/置信度/概率条） | 图片接进 RawImage | 工单字段 |
| 12/04 五 | 预警等级 UI 与图例 | 四案例数据校验 | 工单生成规则 |
| 12/05 六 | 任务状态机（巡检→诊断→决策） | 模型训练推进 | 结算页文案 |
| 12/06 日 | 周会，导师看 demo | 修问题 | 记录问题 |
| 12/07 一 | 结算与评分 | 指标表 | QA 初稿 |
| 12/08 二 | 四案例切换、错误处理 | 真实结果替换假数据 | 演示脚本 |
| 12/09 三 | 视觉打磨（材质、灯光） | 稳定性与性能 | PPT 骨架 |
| 12/10 四 | 简单动效（可选） | 打包测试 | PPT 内容 |
| 12/11 五 | 连续 10 次测试，build v1 | 录屏脚本 | 讲稿 |
| 12/12 六 | **冻结 tag v1.0，彩排 1** | 冻结 | 计时记问题 |
| 12/13 日 | 导师模拟答辩 | 修问题 | QA 30 |
| 12/14 一 | 按意见改 | 指标表定稿 | 视频录制 |
| 12/15 二 | 打包离线包 | 代码归档 | PPT 定稿 |
| 12/16 三 | 彩排 2 | 操作演练 | 提问核对 |
| 12/17 四 | 换机、断网彩排 | 装机演练 | 材料清点 |
| 12/18 五 | 投影、无声音彩排 | 备份机 | 打印胶装 |
| 12/19 六 | 现场踩点 | 设备测试 | 签到材料 |
| 12/20 日 | 操作 | 主讲 | 计时应急 |

**12/02 是生死线。** 打不出 exe、点不了轴箱、读不出 JSON，当晚就切回网页版，别拖到 12 月 5 日。

## 工程目录规范

```
zhixing-unity/
  Assets/
    _Project/
      Scenes/          Main.unity        ← 只有吴宣改
      Scripts/
        Data/          DiagnosisData.cs  CaseLoader.cs   ← 刘晨
        UI/            HUD.cs  PanelDiag.cs              ← 吴宣
        Flow/          GameFlow.cs  Score.cs             ← 吴宣
      Prefabs/
      Materials/
      Textures/
      Fonts/           SourceHanSans-SDF.asset
      StreamingAssets/
        cases.json     ← 刘晨导出，只读
        score.json     ← 涂李康维护
        img/           ← 三张图，复用网页版
    ThirdParty/
  Packages/
  ProjectSettings/
  docs/
```

下划线开头让 `_Project` 排在前面；所有自建资源都放里面，不散落在 `Assets` 根下。

## 拿到这份目录后做什么

1. 用 Unity Hub 新建工程到 `D:\code\zhixing-unity`（**不要放 OneDrive**）。
2. 把 `gitignore.txt` 复制成项目根的 `.gitignore`，`gitattributes.txt` 复制成 `.gitattributes`。
3. 把 `cases.json` 和 `score.json` 放进 `Assets/StreamingAssets/`，`img/` 从 `zhixing-mvp/web/img` 复制过去。
4. 把 `Scripts/DiagnosisData.cs`、`Scripts/CaseLoader.cs` 放进 `Assets/_Project/Scripts/Data/`，`Scripts/LevelPalette.cs` 放进 `Assets/_Project/Scripts/UI/`。
5. 按 `前置准备清单.md` 逐项打勾。
6. 按 `协作规则.md` 开始每天推代码。

详细步骤见同目录三份文档。
