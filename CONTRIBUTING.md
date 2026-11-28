# 参与开发 · 三人协作上手

给吴宣、涂李康：照这一页做完，你就能在**自己的电脑**上跑起项目、改自己负责的文件、推到 GitHub，不会影响别人。

首次约 **20 分钟**，之后每天 **2 分钟**。

---

## 0. 先装两样东西

| 软件 | 版本 | 下载 | 装的时候注意 |
| --- | --- | --- | --- |
| Git | 2.40+ | <https://git-scm.com/download/win> | 一路默认即可 |
| Python | 3.10+ | <https://www.python.org/downloads/> | **必须勾 `Add python.exe to PATH`** |

装完在开始菜单搜 **Git Bash** 打开，后面的命令都在它里面敲。检查：

```bash
git --version
python --version
```

两条都出版本号才能继续。VS Code 可选，但强烈建议装。

---

## 1. 一次性配置

```bash
# 你的名字，团队里能认出来就行
git config --global user.name "吴宣"

# 你的 GitHub 邮箱，必须和账号一致，否则提交不算你的
# 拿法：GitHub 头像 → Settings → Emails → 复制 xxx@users.noreply.github.com
git config --global user.email "你的邮箱@users.noreply.github.com"

# 中文文件名不显示成 \344\270\255 这种乱码
git config --global core.quotepath false

# pull 时用 rebase，历史干净（团队约定）
git config --global pull.rebase true
```

> 邮箱为什么用 noreply：仓库是**公开**的，真邮箱会被爬虫抓去发垃圾邮件。

---

## 2. 把项目拉下来

```bash
cd ~
mkdir -p Projects && cd Projects
git clone https://github.com/black-liucheng/zhixing-bearing-phm.git
cd zhixing-bearing-phm
```

**不要放在 OneDrive、桌面同步盘或中文路径下。** 同步进程会锁住 `.git`，轻则报错，重则仓库损坏。放 `C:\Users\你的用户名\Projects\` 最稳。

拉完看一眼：

```bash
ls
# 应该有：README.md  CONTRIBUTING.md  docs  unity方案  unity-client  zhixing-mvp
```

---

## 3. 第一次跑起来

```bash
cd zhixing-mvp
python server.py
```

浏览器打开 <http://127.0.0.1:8000>，能看到四个案例、点「运行诊断」出结果，环境就没问题了。关服务按 `Ctrl + C`。

---

## 4. 每天的三步

### 开工先拉

```bash
cd ~/Projects/zhixing-bearing-phm
git pull
```

### 干活只改自己的文件

| 谁 | 归你 | 别碰 |
| --- | --- | --- |
| 刘晨 | `zhixing-mvp/model/`、`contract/`、`server.py`；`unity-client/Assets/StreamingAssets/cases.json` | `web/`、场景文件 |
| 吴宣 | `zhixing-mvp/web/`、`data/cases/`；`unity-client/`（团结引擎工程） | `model/`、`rules/` |
| 涂李康 | `zhixing-mvp/rules/`、`unity方案/score.json`、答辩材料 | 不需要装引擎 |

`unity-client/Assets/_Project/Scripts/` 三个人都会用到，按文件分：`DiagnosisData.cs`、`CaseLoader.cs` 属刘晨，`LevelPalette.cs` 属吴宣。

`README.md`、`.gitignore`、`.gitattributes` 是三人共用的，改之前先在群里说一句。

### 收工提交并推送

```bash
git status                # 看改了哪些，确认没多出奇怪文件
git add -A
git commit -m "web: 轴箱点击加高亮"
git pull --rebase         # 再拉一次，防止别人刚推过
git push
```

第一次 `push` 会弹浏览器让你登录 GitHub，登一次以后就不用了。

### 吴宣专用：团结引擎工程

- 引擎用 **团结引擎 Tuanjie 1.6.14**（内核 `2022.3.61t15`）。三个人装**完全相同的版本号**，装之前先在群里报一下。
- 工程**已经在仓库里**（`unity-client/`，刘晨建好并验证过导入和脚本编译）。用 **Tuanjie Cowork**（旧版叫 Tuanjie Hub）添加/打开已有项目 → 选到 `unity-client/`，**不要再新建工程**。
- 工程设置已固定为 Visible Meta Files + Force Text，不要改；`Packages/manifest.json` 已精简，别随手加包。
- 提交前**关掉编辑器**，否则 `Library/`、`Temp/` 会被锁。
- `unity-client/Assets/_Project/Scenes/` 里的场景只有你能改，别人要改东西给你预制体或提需求。

---

## 5. 提交信息怎么写

格式 `模块: 干了什么`：

```
web: 轴箱点击高亮
model: 加混淆矩阵输出
rules: 警告级阈值从 0.6 改到 0.65
docs: 补答辩讲稿第二页
unity: 诊断面板加概率条
```

别写 `update`、`修改`、`.` —— 一个月后你自己都看不懂。

---

## 6. 三条铁律

1. **只改自己名下的文件。** 要改别人的，先在群里说。
2. **Unity 开着的时候不要 commit。** 会锁 `Library/`、`Temp/`，还可能把重导入的中间状态提交上去。
3. **`git status` 里出现 `Library/`、`Temp/`、`*.zip`、大图片，立刻停下问刘晨。** 说明 `.gitignore` 没生效或被 `git add -f` 强加了。

---

## 7. 报错了查这张表

| 现象 | 原因 | 怎么办 |
| --- | --- | --- |
| `Failed to connect to github.com:443 over proxy 127.0.0.1` | 本机有个失效的 git 代理 | `git config --global --unset http.proxy` |
| `LF will be replaced by CRLF` | 换行符提示，不是错误 | 忽略 |
| 中文文件名显示 `\344\270\255` | 没配 quotepath | `git config --global core.quotepath false` |
| `push` 被拒 `Updates were rejected` | 别人先推了 | `git pull --rebase` 后再 `push` |
| `cannot pull with rebase: You have unstaged changes` | 有没提交的改动 | 先 `git add -A && git commit -m "wip"` 再 pull |
| 出现 `CONFLICT` | 两人改了同一处 | **停手，截图发群里 @刘晨**，不要自己硬合 |
| `'python' 不是内部或外部命令` | 装 Python 没勾 PATH | 重装并勾上 PATH |
| 页面 404 或空白 | 服务没起或端口被占 | 确认终端里 `python server.py` 还活着 |
| Unity 打开白屏 | 场景没进 Scenes In Build | 找吴宣，`File → Build Settings` |

**真冲突了**，小团队最省事的做法是：谁的改动少谁重做，别硬合。

---

## 8. 每日节奏

- 开工：`git pull`
- 22:30 群里三行：今天完成什么 / 没完成什么 / 明天第一件事
- 吴宣多一句：**今天工程能进 Play 吗？**
- 周日 20:00 周会，之后 `git tag v0.x`

---

## 9. 现在就做这一件

```bash
git clone https://github.com/black-liucheng/zhixing-bearing-phm.git
cd zhixing-bearing-phm/zhixing-mvp
python server.py
```

跑起来截个图发群里，onboarding 就算完成。
