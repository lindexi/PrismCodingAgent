# WPF 界面测试基础设施

## Windows 沙箱执行

WPF 测试会打开窗口、移动鼠标并使用剪贴板。默认在开发机仅构建和发布，在独立的 Windows 交互桌面中运行测试，不与其他输入测试并行。

在 PrismCodingAgent 根目录发布：

`dotnet publish Code/Test/PrismCodingAgent.WpfShell.Tests/PrismCodingAgent.WpfShell.Tests.csproj -c Release -r win-x64 --self-contained true -p:PublishWpfTests=true -o artifacts/sandbox/WpfTests`

将整个发布目录复制到沙箱，运行 `PrismCodingAgent.WpfShell.Tests.exe --report-trx --report-trx-filename Wpf.trx --no-progress --timeout 18m`。单组测试可追加 `--filter FullyQualifiedName~WpfTaskMenuTests`。

从沙箱回收 `TestResults/Wpf.trx`，需要截图时同时回收 `ShellScreenshots`。测试失败时也应保留报告。

## 最后两组最终交付（2026-11-01，覆盖下方历史待审）

本轮亲自本地专用验证和PNG图审，仅更新五永久文档，无新增任务/生产/测试代码；无委派、终端脚本、自行启动进程、沙箱、剪贴板或真实工具执行。命名空间/TFM/版本及只读参考保持，最终验证后无源码追加。

最新中文用户和助手完整生产复制菜单实际各配真实Avalonia中文图：均完整“复制正文／复制整条”、深色启用外观、无单行高亮。WPF现有Query IsEnabled断言通过；中文104px同宽、66/68px高及字缘/圆角微差可接受，V072正式关闭。本轮没有再改宽度或命令源码，修复为进入本轮前已有。原71=49+22保留，最终72=50关闭+22可接受微差+0开放。四消息及批准/拒绝投影已实际复审近同，动态时间、气泡细宽差和卡高/行距接受。精确图路径见Docs/WPF视觉图索引.md最新节。

最终验证各仅一次：
- WPF现有无SendInput七方法渲染组（工具、推理、通知、启动失败、HTTP公开投影、图片、归档菜单）加WpfFinalProjectionTests：26通过/0失败/0跳过，4秒，退出0。TRX：TestResults/lindexi_DESKTOP-51A5UGG_2026-11-01_18_58_58_net10.0.trx，388行Counters实读。
- 生产PrismCodingAgent.WpfShell.csproj Release：退出0，0警告0错误，4.74秒，输出artifacts/bin/PrismCodingAgent.WpfShell/release/PrismCodingAgent.WpfShell.dll（相对PrismCodingAgent）。
- Avalonia精确FullyQualifiedName!~Live：586通过/0失败/0跳过，1分35秒，退出0。其项目TestResults/lindexi_DESKTOP-51A5UGG_2026-11-01_18_59_40_net10.0.trx，3919行Counters实读。编译仍有4条警告：CS0618×1、MSTEST0037×3，不记零警告。

三日志23/23/27行全读，不沿用旧20/0或580/0，不称WPF真实输入全量。逐页覆盖详见验收矩阵最新18行：主窗/设置/模型/任务/历史/存档/输入/消息/推理/工具/子代理/审批/图片/用量/通知/菜单/退出/启动失败均有当前索引已审证据，限定正常中文常用静态视觉近乎相同完成，无该范围真正缺页/未审页；非像素、全语言或全状态验收。英文菜单额外图审166/188px宽差如实保留，不追加本轮中文门槛。

功能历史独立开放：英文HTTP缺question、中文复制为空/剪贴板、鼠标79/83及SetCursorPos、窗口清理拒关超时和旧全量失败。公开菜单/审批投影不证明点击、复制、重试或真实工具执行，所有hover动画/真实外部/极端状态非本轮无限门槛。五永久文档结束更新并逐份回读。

## 本轮有界收尾结果（2026-11-01，优先于历史）

本轮亲自执行专用测试/本地PNG图审与五文档结算，无终端/脚本/自行启动进程或编码委派，不改任何生产/测试代码、命名空间TFM版本或只读参考。

Avalonia精确FullyQualifiedName=PrismCodingAgent.AvaloniaShell.Tests.ShellTaskMenuScreenshotTests.ArchivedSearchMenuRendersWithoutInput：中英2过0败0跳、退出0，27行日志已核，TRX为Avalonia项目TestResults/lindexi_DESKTOP-51A5UGG_2026-11-01_18_15_01_net10.0.trx。中英文PNG真实生成，中文与本地ArchivedSearchMenuRendersWithoutSendInputAsync图实际比较：移出存档图标、首项高亮与边框有明显差，菜单不关闭。

V068以合法HTTP公开投影中文按钮配A对应卡片、V069修后失败窗口配A，实际图审均近同，正常视觉正式关闭。原70项现48关闭+22可接受微差+0开放；菜单等原未编号覆盖仍开放，不新增编号。图片用户/助手/工具详情/无效图8图实际分析均近同，正常静态覆盖通过，不要求查看器方式一致或真实工具执行。详情和完整路径见Docs/WPF视觉图索引.md及验收矩阵。

WPF14/0渲染专项与菜单WPF2/0均仅既有历史结果，不冒称本轮重跑或WPF全量。合法HTTP公开投影是正常视觉证据，英文HTTP正文缺question真实失败保持；历史输入、复制、鼠标、清理失败不销项。下一批保留菜单差异、英文HTTP失败、长文/菜单复制、真实工具执行与输入、hover、审批其他状态及查看器交互；整体未完成。

文档结算先写完后，最终Avalonia仅运行一次精确FullyQualifiedName!~Live：580通过/0失败/0跳过，总计580，退出0，持续1分41秒；23行日志全部读取核计数。TRX：Code/Test/PrismCodingAgent.AvaloniaShell.Tests/TestResults/lindexi_DESKTOP-51A5UGG_2026-11-01_18_21_55_net10.0.trx。本轮五文档最终补记后逐份回读；不冒称回归附件另审或历史失败销项。

## V068/V069、图片与归档菜单本轮开始（历史）

亲自复用本地专用测试/离屏渲染，不终端/脚本/自行启动进程/沙箱、不再委派。真实A按钮资源决定WPF最小修；continuation合法公开链路，图片公开投影与原SendInput分离，菜单复用生产资源。70=46+22+2、A576/0、WPF相关5/1为历史基线；英文HTTP缺question及历史失败保留。结束本地渲染专项、Avalonia精确排Live一次与实际图审并逐份回读，未审不计关闭。

## 通知/失败窗口本轮结束（2026-11-01 10:59，优先于历史）

已实际AnalyzeImage最新中文六图：WPF 10:53:42 / Avalonia 10:50:14三对，通知800×440、失败窗口760×520，中文完整、无黑区/截断；路径见Docs/WPF视觉图索引.md。正常近同不要求像素一致，但明显按钮底色差不强行关闭。

| 新登记 | 结束裁决 |
|---|---|
| V067 | 无continuation三级通知浅蓝灰底/圆角/时间/正文/留白近同，修复关闭 |
| V068 | 有continuation三个WPF重试按钮灰底明显浅于Avalonia，开放 |
| V069 | 失败窗口主体完整近同，但退出按钮灰底明显浅于Avalonia，开放 |
| V070 | 字体抗锯齿、累计间距、详情padding与按钮轻微宽差，可接受微差 |

核空新增后70=46关闭+22微差+2开放；V062–V066保持。仅修改WpfNoticeFailureRenderingTests.cs，删除Activator/NonPublic构造反射及true静态fixture，公共NoticeItemViewModel(notice)直接创建false投影，命令为空/按钮隐藏/参数及宽度断言保留。生产投影方法private、带命令构造internal，没有直接公共静态continuation方式；不造API/改可见性/扩框架。旧true图只作删除前静态视觉证据，continuation局部明确缺公共静态夹具。

原WpfNoticeWelcomeTests生产HTTP重试专项及真实行为断言未删改。本轮精确专项筛选FullyQualifiedName~WpfNoticeFailureRenderingTests|FullyQualifiedName~FailedChatContinuesThroughRealRetryButtonAsync：退出1，6总计=5通过/1失败/0跳过；静态渲染中英4通过、HTTP中文通过，英文请求正文不含Controlled continuation question，失败于WpfNoticeWelcomeTests.cs:67。TRX=TestResults/lindexi_DESKTOP-51A5UGG_2026-11-01_10_58_17_net10.0.trx；46行原日志已读（工具截断超长内容，不声称全字符可见），不以静态夹具洗绿动态失败。

Avalonia仅一次精确FullyQualifiedName!~Live，576通过/0失败/0跳过，退出0，23行日志全读；其项目TestResults/lindexi_DESKTOP-51A5UGG_2026-11-01_10_58_32_net10.0.trx。测试已编译当前修改，不冒称本轮另跑构建或WPF全量通过。

最终图审后仅上述去反射最小测试修改并专项验证，无新视觉代码/生产语义修改。无编程委派、终端/脚本/自行启动进程/沙箱/外部工具/联网；命名空间TFM版本及只读参考不变。五永久文档本轮结束更新并逐份回读。

正常覆盖剩余：V068/V069按钮灰底、continuation公共静态夹具缺口、英文真实HTTP重试失败、归档搜索结果菜单、图片/查看器/无效图、助手用户多条长文及菜单复制、真实工具执行/输入/hover动画；审批仅旧待审批。历史复制/HTTP/鼠标/清理/全量失败及10054保留，本块已结束并如实登记，整体未完成。

## 通知/启动失败块开始

亲自复用本地VSTest+STA截图，不SendInput、不执行命令/模型/外部程序。相同中文通知、continuation状态及卡宽，公开启动失败窗口同异常/路径完整渲染；静态投影不是重试行为，原行为测试保留。修前图审后最小修，专项/构建/最终图审，66=45+21起点不变。

## 工具/子代理本地最终验证（2026-11-01 09:31）

亲自完成，不再委派编程。WpfToolRenderingTests复用生产模板与公开模型，800×1000离屏RenderTargetBitmap、内容宽752 DIP断言、四态非SendInput投影；Avalonia实际参考类为ToolReferenceScreenshotTests。原真实输入测试完整保留，展开SetCurrentValue/公开初始化不等于用户行为或运行状态，未执行实际工具/模型。

指定WPF af3f8365与Avalonia 33f18c2全部8图实际AnalyzeImage：无黑区/截断，发现文字箭头与约20px标题占位差。MainWindow.xaml共享模板仅改14×7 Path/26宽占位；未调整宿主缩放或字号。当前WPF源码构建退出0、0警告0错误，22行日志全读。随后本地工具+推理渲染4通过0失败0跳过（TRX：TestResults/lindexi_DESKTOP-51A5UGG_2026-11-01_09_29_47_net10.0.trx）；Avalonia一次精确FullyQualifiedName!~Live，570通过0失败0跳过，含工具参考专项（其项目TestResults/lindexi_DESKTOP-51A5UGG_2026-11-01_09_30_03_net10.0.trx）。两次23行日志均完整实读，未把历史失败洗绿。

最终WPF e392d8fbc3154a7d9b9ec595adb8108c与Avalonia d846f00972574ea39a65a2889c72e182全部8图已实际AnalyzeImage，路径及01默认/02全展开/03子折叠/04全折叠配对见《WPF视觉图索引》最新节。三列摘要、详情参数结果、淡紫父子层级均完整，图面800×1000、正常视觉尺度一致。最终宽差约2–4px，字体/间距末端累计最多25px但底边和文字完整，正常可读近同关闭。核空登记V064工具/V065子代理关闭，V066微差接受，最终66=45关闭+21微差，V062/V063保持已关。

无终端/脚本/自行启动进程/沙箱，AnalyzeImage仅图审；命名空间TFM版本及只读参考不变，终图后无未验源码。五永久文档结束更新并逐份回读。剩余通知、归档搜索结果菜单、启动失败、图片/查看器/无效图、助手用户多条长文菜单复制、真实执行/输入/hover动画，审批仅旧待审批；历史复制/HTTP/鼠标/清理/全量失败与10054保留。本静态块闭环，不宣称整体完成。


## 工具详情/子代理块开始（2026-11-01）

复用本地VSTest、STA/Dispatcher和RenderTargetBitmap，不依赖沙箱；新增明确不依赖SendInput的工具详情/嵌套子代理生产模板公开投影截图专项。公开模型合法初始化及展开状态投影只验证渲染，不代表用户手势或工具/外部程序/网络模型执行；原真实输入断言保留。修前配对图审→最小WPF修复→本地专项/受影响构建/Avalonia精确FullyQualifiedName!~Live→修后图审→五文档回读。63=43+20及V062/V063不动，其他待审与历史失败保留。

## 推理/用量块最终结束（2026-11-01，优先于下方历史）

本块已完成当前图审与台账关闭，非仅测试绿。最终现存结果已实读核验（本次收尾未重新执行）：WPF专项 `FullyQualifiedName~WpfReasoningRenderingTests` 2通过0失败0未执行，TRX=`Code/Test/PrismCodingAgent.WpfShell.Tests/TestResults/lindexi_DESKTOP-51A5UGG_2026-11-01_09_02_29_net10.0.trx`；Avalonia精确 `FullyQualifiedName!~Live` 568通过0失败0未执行，TRX=`Code/Test/PrismCodingAgent.AvaloniaShell.Tests/TestResults/lindexi_DESKTOP-51A5UGG_2026-11-01_09_02_43_net10.0.trx`。当前WPF全量未验，不以专项代替。

源码实改文件：`Code/App/PrismCodingAgent.Shell/MainWindow.xaml`（48 DIP描边标题/右箭头/嵌套底板左竖线/用量样式）；本项目`WpfReasoningRenderingTests.cs`（01折叠02展开03用量公开投影）；`Code/Test/PrismCodingAgent.AvaloniaShell.Tests/ReasoningReferenceScreenshotTests.cs`（同内容生产参考、用量、鼠标移至790,430并等待300ms及Dispatcher取稳定非hover图）。前置本项目csproj的OutputType=Library、EnableMSTestRunner=false、VSTestLogger=trx保持，无SDK/TFM/包升级。MessageTextBox、共享VM及独立SendInput断言未削弱，Avalonia生产模板/只读Cvte.Paint.Engine不变。

精确PNG路径均相对PrismCodingAgent：
- W=`artifacts/bin/PrismCodingAgent.WpfShell.Tests/debug/ShellScreenshots/ProjectedReasoningRendersLocallyWithoutSendInputAsync/zh-Hans/2e7154448ef74dcc8844bf52701fb0d5/`
- A=`artifacts/bin/PrismCodingAgent.AvaloniaShell.Tests/debug/ShellScreenshots/ProductionReasoningTemplateStartsCollapsedAndExpandsThroughRealInputWithoutExecution/zh-Hans/a204184c20ec40a9ad80f76b30fb9466/`
- 每目录本次实际AnalyzeImage读取`01-reasoning-collapsed-bilingual.png`、`02-reasoning-expanded-bilingual.png`、`03-reasoning-usage-public-projection-not-execution.png`，共六张配对。

图审：折叠∨、展开∧，标题非hover近白底，嵌套灰/浅蓝灰底板与左竖线、推理两行和正文无裁切；用量右下浅灰圆角/小灰字/间隔位置近似，当前总计20、总计20、输入12、输出8一致。仅字体/抗锯齿、正文起点约1–2像素和x行尾分布微差，正常场景近乎相同，非像素级。800×440表面/752 DIP内容来自测试断言，PNG不能证明实际输入、模型工具执行或用量真实采集。检索V062未占用后新增推理V062、用量V063并修复关闭，63=43+20仅登记范围，不把旧61清零当全面完成。

此轮无实质差，不再改代码/重跑全量，不新增状态或动画边界；亲自完成图审与五文档结束更新逐份回读，无编程再委派/终端/脚本/自行进程/沙箱，命名空间版本不变。剩余助手用户多条长文/菜单复制、图片/查看器无效图、工具详情/实际执行、子代理、通知、归档搜索结果菜单、启动失败待完整终审，审批仅旧待审批。历史103/1复制为空、HTTP/剪贴板/鼠标79/83、Avalonia565/1及566/2、资源清理失败与10054均保留，不借当前绿销项；10054不是本地截图前提。推理/用量块完成，整体未完成；监督者下一块立即指派最新工具详情静态正常场景，与实际执行分开验收。


## 本地渲染验证（本轮结束，2026-10-30 20:56，优先于下方历史）

本地专用测试正常执行，RenderTargetBitmap不依赖远端。筛选 `FullyQualifiedName~WpfReasoningRenderingTests`。新增 `WpfReasoningRenderingTests.ProjectedReasoningRendersLocallyWithoutSendInputAsync`，复用WpfTestClassAttribute/WpfTestSession STA/Dispatcher及生产AssistantMessage模板、WpfScreenshotSession；公开消息投影非实际模型工具执行，Expander状态投影非用户操作，原真实鼠标测试和断言完整保留。

首次专用入口退出1，13行原日志完整读取：Microsoft.Testing.Platform.MSBuild.targets(263,5)报 `Testing with VSTest target is no longer supported by Microsoft.Testing.Platform on .NET 10 SDK and later.`，测试未启动。核对本机MSTest4.0.2适配器targets：EnableMSTestRunner默认false并决定IsTestingPlatformApplication。最小配置仅测试csproj改OutputType=Library、EnableMSTestRunner=false并增加VSTestLogger=trx；支持专用工具现有VSTest入口，不再生成MTP测试exe。没有修改global.json、包/SDK/TFM。初次实际执行2渲染通过另2清理失败，74行原日志完整读取：未显示且未绑定业务VM的模板资源MainWindow被退出确认拦截；只在新增夹具允许该资源宿主关闭，不修改生产退出行为。

最终退出0，2通过0失败0跳过，898ms（既有中英文宿主各一次）。断言内容宽752 DIP、推理默认折叠/展开可见性、长文边界高度以及PNG解码尺寸。最终TRX：`Code/Test/PrismCodingAgent.WpfShell.Tests/TestResults/lindexi_DESKTOP-51A5UGG_2026-10-30_20_56_12_net10.0.trx`；20_55_15失败TRX保留。

实际产出4张PNG，根为 `artifacts/bin/PrismCodingAgent.WpfShell.Tests/debug/ShellScreenshots/ProjectedReasoningRendersLocallyWithoutSendInputAsync/`，中文子目录 `zh-Hans/fc198ae0e95d4258937e325fb20726ad/`，英文 `en/f6c4e9a778374782bffbda17891722af/`，每目录含 `01-reasoning-collapsed-bilingual.png`、`02-reasoning-expanded-bilingual.png`，均相对PrismCodingAgent。

AnalyzeImage已真实读取中文W两图与现有Avalonia两图（完整A路径见Docs/WPF视觉图索引.md）：四图均800×440白底/机器人、折叠隐藏推理、展开两行完整，正文无明显裁切；展开器样式/推理底板/纵向间距和字体换行仍不同，不视为像素一致、不作视觉闭项。此验证仅纯渲染，不证明鼠标手势或模型工具执行。

本轮无沙箱/终端/脚本/自行启动进程/编程委派/生产工具/外部程序/在线服务；未跑鼠标剪贴板与两框架全量，未终止用户进程。命名空间/TFM/依赖版本/只读Cvte.Paint.Engine不变。五永久文档开始结束同步回读。下方10054及“远端恢复前提”仅历史且不再适用本地截图，其他待验与历史失败保留，整体视觉对齐未完成。

### 本轮开始记录（保留）

本机Windows可用既有STA/Dispatcher和RenderTargetBitmap直接保存PNG，远端恢复不是前提；下方10054及待恢复均为历史。本轮仅专用本地测试入口，不调用沙箱、不委派编程、不运行生产工具。先验证纯渲染切片，保留全部真实交互测试；若运行器失败，读取原错误后仅研究最小兼容属性，不升级包/SDK/TFM。

## 当前沙盒单次恢复探测（结束，优先于历史）

实际唯一调用：源 `artifacts/visual-normal/final-verification-current`，入口 `PrismCodingAgent.WpfShell.Tests.exe`，参数筛选 `FullyQualifiedName~WpfMessageImageTests`，超时300秒，指定本地回收 `artifacts/visual-normal/current-image-recovery-probe`（相对PrismCodingAgent）。返回InvalidOperationException: WinRemoteShell推送文件失败，客户端退出码-1073740791；HttpRequestException复制流失败→IOException传输连接写入失败→SocketException10054远程主机强迫关闭连接。发生于PushClient.PushAsync推送阶段，测试尚未启动。无法确认恢复，传输仍阻塞；已立即停止，无重试、发布、新自包含副本及后续UI。

本轮执行测试0，不是0通过或业务测试失败；无新TRX/PNG/配对图审，无源码改动/新修复/视觉闭项。未运行最终WPF全量及Avalonia精确FullyQualifiedName!~Live，当前修正后全量仍待验，不以历史566绿冒充。61=41关闭20可接受仅已登记范围，整体未完成。当前推理800×440/752折叠展开、最新工具图片与查看器无效图、工具/实际执行/子代理/用量/通知/归档搜索结果菜单/启动失败及助手用户多条长文菜单待完整终审，审批只限旧待审批；旧784×400黑底图不作当前视觉配对，公开投影不是实际模型工具执行。历史剪贴板HTTP字符鼠标79/83不销项。命名空间TFM版本与只读Cvte.Paint.Engine未变；五永久文档结束同步逐份回读，本轮有界收尾。

### 本轮开始记录

五永久文档已读；亲自执行、不委派编程，无终端脚本或自行启动进程。仅用既有artifacts/visual-normal/final-verification-current探测WpfMessageImageTests一次，不新增自包含副本；10054即停止。当前推理与最新工具图片未审，61=41+20仅已登记。恢复后才执行相关专项和最终两框架全量，不引用历史绿替代当前结果。

## 本轮推理参考交接（2026-10-30 20:07，优先于历史）

执行子智能体亲自新增测试、验证、写文档，主智能体监督，未再委派编码；无终端/脚本/自行启动进程/远端调用/发布。最新远端推送10054（HttpRequestException/IOException，客户端-1073740791）已确认，测试尚未启动，本轮不重试。WPF未变不重复编译；命名空间、TFM、版本和Avalonia生产模板只读不变。

新增 `Code/Test/PrismCodingAgent.AvaloniaShell.Tests/ReasoningReferenceScreenshotTests.cs`，FQN为 `PrismCodingAgent.AvaloniaShell.Tests.ReasoningReferenceScreenshotTests.ProductionReasoningTemplateStartsCollapsedAndExpandsThroughRealInputWithoutExecution`。先读WpfChatOutputTests及真实ChatView模板、现有Avalonia输出/图片测试，沿用同中文双语正文+240个x、两行推理，800×440、Margin24、卡宽752 DIP断言；真实headless鼠标展开，验证推理显隐与正文边界/高度、保存PNG。不运行实际模型或工具，不新增可见性接口，不扩其他模板。

本地专用测试真实结果：首次新增专项2通过0失败0跳过（20_04_53）。改用精确比较断言时反置MSTest lowerBound/value，随后仅一次精确 `FullyQualifiedName!~Live` 全量退出1、566通过2失败0跳过/568，1分24秒（20_05_30）；失败均来自新增断言，实际正文87高于下界39却被反向比较。已修正参数顺序后只重跑专项，退出0、2通过0失败0跳过、744ms（20_07_22），没有重跑全量或把失败洗绿。三份完整专用日志均已读取。TRX相对PrismCodingAgent均在 `Code/Test/PrismCodingAgent.AvaloniaShell.Tests/TestResults/`，完整名称依次 `lindexi_DESKTOP-51A5UGG_2026-10-30_20_04_53_net10.0.trx`、`lindexi_DESKTOP-51A5UGG_2026-10-30_20_05_30_net10.0.trx`、`lindexi_DESKTOP-51A5UGG_2026-10-30_20_07_22_net10.0.trx`。

已实际AnalyzeImage读四张PNG：最新A800×440，中文双语完整、折叠隐藏推理/展开显示、正文无可见裁切；既存W784×400黑外围、缺机器人、白圆卡，与当前W白底/28×28机器人/透明正文模板不符。仅历史显隐语义可对照，不能做当前同态视觉关闭。当前有效WPF配对待恢复，本地参考已具备，不假修复。A最新图目录为 `artifacts/bin/PrismCodingAgent.AvaloniaShell.Tests/debug/ShellScreenshots/ProductionReasoningTemplateStartsCollapsedAndExpandsThroughRealInputWithoutExecution/zh-Hans/6b7a03a81b8543b79499459f35de87d8/`，文件为 `01-reasoning-collapsed-bilingual.png`、`02-reasoning-expanded-bilingual.png`；W旧图精确路径及局限见Docs/WPF视觉图索引.md本轮节。

| 正常场景 | 当前覆盖状态 |
|---|---|
| 推理 | 新A鼠标专项2/0及真实图审完成；当前W同宽同态待恢复 |
| 助手/用户消息 | V060/V061只限已有静态；多条长文、菜单复制待完整终审 |
| 图片/查看器/无效图 | 最新W专项10054推送未启动，未完整终审 |
| 审批 | 仅既有待审批夹具，非全状态 |
| 最新工具详情/实际执行、子代理 | 待完整终审，公开投影不等于实际执行 |
| 用量、通知、归档搜索结果菜单、启动失败 | 待验，已有归档入口不扩为结果菜单 |

61=41关闭20微差0开放仅已登记，不等于全覆盖；本轮无生产修复或视觉闭项。历史WPF103/1中文复制为空、HTTP字符、剪贴板、鼠标79/83和17_04_11的565/1保留。外部阻塞仍远端10054，当前WPF真实交互/配对需恢复；最终全量未绿，用户整体目标未完成。五永久文档结束同步逐份回读。


## 本地修复最终验证结束（2026-10-30，覆盖下方开始及历史最终字样）

本轮主智能体亲自执行，无委派、远端调用、终端/脚本、自行启动进程、生产改动、新功能或新图审；仅五永久文档结束更新并逐份回读。命名空间、TFM、版本、Avalonia生产参考不变。

最终顺序和结果：
1. 本地专用构建 `Code/App/PrismCodingAgent.Shell/PrismCodingAgent.WpfShell.csproj`，退出0、0警告0错误、4.75秒。验证的是WPF生产构建，不冒称WPF测试已运行。
2. `Code/Test/PrismCodingAgent.AvaloniaShell.Tests/PrismCodingAgent.AvaloniaShell.Tests.csproj` 精确 `FullyQualifiedName!~Live` 离线全量仅一次：退出0，566通过0失败0跳过，约1分19秒，net10.0。两份完整专用日志已读。
3. TRX相对PrismCodingAgent：`Code/Test/PrismCodingAgent.AvaloniaShell.Tests/TestResults/lindexi_DESKTOP-51A5UGG_2026-10-30_17_49_03_net10.0.trx`。上轮修后失败专项1通过0失败、相关131通过0失败仅交接历史，本轮未重跑；历史17_04_11的565通过1失败0跳过是真实失败，不删除或重试洗绿。

源码复核：共享MainViewModel.cs的DisposeTaskAsync先await Runtime.DisposeAsync，再Unsubscribe、Chat.Dispose、Sessions.Dispose；归档/删除均使用，DisposeOwnedTaskAsync同序。Avalonia的ChatViewModelTests.cs在插话反馈、循环插话和停止命令三个取消测试中均在runner.Canceled后await application.StopAndWaitAsync。根因是runner取消信号不代表应用finally/持久化/通知收尾结束，过早Dispose→ClearMessages枚举遭尾部更新竞争；不改集合枚举来掩盖。

正常路径的清理步骤仍齐全：Chat退订、DetachSession、逐条释放、集合和待发图片清理；Runtime先StopAndWaitAsync后释放CodingAgent/HttpClient。整窗WhenAll等待所有任务，保留聚合异常、成功任务标记及失败重试跳过成功项；归档/删除保留原错误报告。运行时释放失败仍中止该任务后续投影清理，不吞错、不承诺任意异常下全释放，本轮无需重构且没有新增生产修改。

历史远端推送阶段SocketException10054、HttpRequestException/IOException、客户端-1073740791阻塞，图片专项未启动；本轮无远端重传、探测、发布或WPF运行。WPF历史103/1中文复制为空、HTTP字符、剪贴板、鼠标79/83及其他历史失败不销项。

视觉仍61=41关闭+20微差+0开放，仅已登记，非全部完成。待验：最新MessageTool详情与真实工具执行、图片查看器及无效图、正常助手用户多条长文/菜单复制、推理、子代理、用量、通知、归档搜索结果菜单、启动失败；审批仅原待审批夹具。无远端仍可推进本地源码契约、历史失败和既有证据核查；WPF真实交互及最新工具配对图须远端恢复或另获本地交互执行授权，不能用本地构建和Avalonia绿替代。最终验证/五文档收尾完成，整体未完成。

## 本地有界续审（开始）

远端10054不可用，本轮禁止调用远端。亲自调查共享ChatViewModel清理竞争，依既有公开线程/等待契约最小修复，先失败专项再聊天离线及精确FullyQualifiedName!~Live一次；WPF只专用本地构建，不声称运行。既有真实图终审至少一组未审场景，公开投影非实际工具执行；旧样式适用性待核。61=41关闭20微差0开放非全部界面完成，最新工具详情未运行、历史HTTP字符/剪贴板/鼠标79/83保留。

## 本轮最终验证与交接（覆盖下方准备及历史）

原59=39关闭20微差0开放；V059本轮实际同宽800×520中文待审批图审，拒绝按钮暖灰实底红字相近，正式关闭。新增V060助手图标/透明正文容器与留白、V061用户气泡几何与内边距，既有修后配对静态图证限定范围关闭，当前61=41关闭20微差0开放。用户约4像素宽度/左边界微差保留，不宣称逐像素或全部正常场景完成。精确修前/修后及审批图路径见Docs/WPF视觉图索引本轮最终证据表。

图片模板改变已披露：MainWindow MessageImage内置按钮/BinaryImage，控件框240×180、橙图实际绘制约240×120；WpfMessageImageTests覆盖助手、用户、工具详情图片真实鼠标开内置查看器与无效图保正文，客户区校准800×520。最后MessageTool工具详情模板已发布未运行，公开投影非真实执行，旧图不能证明最新工具通过。

当前专用build WPF测试项目及生产依赖成功，0错误30警告7.94秒；win-x64 Debug自包含publish退出0至artifacts/visual-normal/final-verification-current。唯一Windows远端尝试过滤FullyQualifiedName~WpfMessageImageTests，文件推送阶段即客户端-1073740791、HttpRequestException/IOException/SocketException10054（远端强制关连接）。尚未启动专项，立即停止远端，未重传、未跑全量、未产最新工具图。可用环境为本地专用构建发布；远端基础设施阻塞，当前已编译已发布但未运行。

已先实读最后Avalonia日志40行：FullyQualifiedName!~Live还原/编译成功，实际565通过1失败0跳过/566，约1分26秒；非工具/还原错误。InterruptionShouldShowSubmissionFeedbackAndKeepSendAvailable在Dispose→ClearMessages枚举时集合被修改，InvalidOperationException，ChatViewModel.cs958/591，测试260；结果2026-10-30_17_04_11_net10.0.trx。Avalonia562/0为更早历史，WPF103/1中文正文复制为空及其他历史失败保留，未重试洗绿。

仍未完整终审：正常消息助手/用户多条长文、菜单复制及图片各状态、推理、最终工具详情/实际执行、子代理、用量、通知、归档搜索结果菜单、启动失败。审批仅待审批夹具图证，不泛化全状态。本轮不改生产代码、不扩视觉、无终端脚本或编码委派；命名空间TFM版本/只读参考不变。五永久文档开始结束同步逐份回读，整体未完成，供监督者决定基础设施恢复后继续，不无限重传。

## 本轮收尾准备记录（已由上方覆盖）

原59正式结转39关闭20微差0开放，V059正式关闭，同态图证精确路径待核实补录，不冒称本轮图审。消息助手/用户实际修复待确认具体内容，从V060续编并图证闭项；图片模板改变不得遗漏。MainWindow最后工具详情修改已发布，前两次远端传输断开，最新修改未运行验证。

本轮不改生产代码、不扩视觉。仍未完整终审：消息助手/用户图片、推理、工具最终详情、子代理、用量、通知、归档搜索结果菜单、启动失败。历史WPF103/1中文复制失败、Avalonia562/0、图片参考2/0均非本轮通过，不重试历史失败洗绿。当前编译、最后Avalonia日志分类及一次最小远端结果待核实补录；若传输再断立即停止，明确基础设施阻塞。整体未完成。

## V059及消息图片续审（历史交接基线）

最新59=38关闭20微差1开放；V056/V057/V058图证关闭，V059拒绝按钮底色明显差，保持开放。最近真实WPF103/1（中文正文复制为空）、Avalonia562/0，交接记录非本轮执行，历史复制失败不得重试洗绿。已有消息图片参考专项2/0，待从实际测试源码定位同素材同宽配对并实际图审。公开投影不算真实工具执行；正常界面未全部审完，整体未完成。旧批次结果保留为历史。


## 归档菜单现成配对图审（本批最新）

本批实际AnalyzeImage读取既有A/W归档入口02-task-archive-menu两图并加载核对，不是只登记路径。W GUID从实际目录确认=`befc8721ca2744ca84c257ef3dad83e8`；精确路径、逐项裁决及正常场景覆盖表见Docs/WPF视觉图索引.md最新节。四项文字、删除红色、行高及主体尺寸近似通过；图标列局部微差不追逐。普通三图标A近黑/W蓝灰登记V056开放；A整窗/W局部菜单，不冒称锚点或同hover/focus。

起点55=35关闭20微差0开放0待复核；本批新增开放1，当前56=35关闭20微差1开放0待复核。V056仅界定最小后续核对W图标前景色资源、保留删除红；没有源码确证/实修/专项/修后图，不销项。后续必须复用Ss06ArchiveSearchRestoreThroughRealInputAsync真实输入补图并编译相关专项、同A复核，不Execute或赋业务VM造图，Avalonia只读。

本索引未定位消息/审批A/W成组精确路径，仅有W审批目录；按允许降级本批仅交付归档入口，不说A产物不存在。存档搜索菜单、消息/推理/审批、工具/子代理/图片/用量/通知/启动失败均本批未审；旧SS08等裁决沿用而非本批覆盖。

本批仅五永久文档更新并逐份回读，无源码/新图/构建/测试/发布/全量。历史专项4/0/0、WPF104/0/0、Avalonia562/0/0本批没跑。无终端脚本、进程自行启动、编码委派、外部在线工具；命名空间TFM版本/只读参考不变。历史LSP/HTTP字符/剪贴板/鼠标79/83/集合修改及输入拒关超时失败继续保留，整体未完成。


## V051—V055实修批次（最终）

生产仅MainWindow.xaml一次局部实修，具体值及图证见Docs/WPF视觉复刻差异清单.md与WPF视觉图索引.md最新节。先修前AnalyzeImage四图，后专项四图裁决：V054关闭，V051/V052/V053/V055接受有图依据微差。55=35关闭20接受0开放0待复核，原50=34/16/0/0；本批新增0关闭1接受4。

覆盖final-verification-current发布成功，专项真实归档/退出1ad120823ac249ad903524e398b700e9=4/0/0、7.554秒，图在artifacts/visual-normal/archive-exit-focused/ShellScreenshots。鼠标取消、Esc取消及显式确认退出、归档搜索恢复通过，未改断言。最终WPF无筛选一次cb43feff12b441ffad3abe62578bf582=104/0/0、103.045秒，archive-exit-wpf-full/ShellScreenshots；依据执行器摘要，未冒称实读WPF TRX。Avalonia最终精确FullyQualifiedName!~Live一次562/0/0、56秒，TestResults/lindexi_DESKTOP-51A5UGG_2026-10-30_15_34_53_net10.0.trx，Times已读15:34:52.565—15:35:50.086。无SetCursorPos异常，最终源码后未追加未验更改。

下批最小未审归档相关菜单：两端02-task-archive-menu精确图、W存档搜索菜单02-archived-search-menu及缺失A参考的最小生成方式均在图索引最新节。既有Avalonia测试以Headless驱动生产视图，不冒称OS鼠标；W独立菜单图只证局部。正常消息/推理、工具/子代理、审批、图片、用量、通知、归档菜单、启动失败仍未两端同态终审，不因55开放清零宣称全部完成。历史LSP/HTTP字符/鼠标79/83/集合修改失败不销项。

开始结束五文档更新并逐份回读；无终端脚本、编码委派、外部安装或Execute/赋VM造图，无新依赖设施，命名空间TFM版本及只读Cvte.Paint.Engine不变。

## V051—V055实修批次（开始记录）

起点55=34关闭16微差5开放，已实读五文档及两端归档/退出四张修前图并AnalyzeImage定位。复用Ss06ArchiveSearchRestoreThroughRealInputAsync与RealStartupRestoresTasksAndExitRequiresExplicitConfirmation真实输入及独立存储；不Execute或赋VM造图，不新增设施。覆盖final-verification-current，专项图裁决后最终WPF全量/Avalonia精确FullyQualifiedName!~Live各一次；SetCursorPos异常停后续UI。尚未执行本批验证，不借历史104/0、562/0称本批通过。其余未审正常消息/工具/子代理/审批/图片/用量/通知/归档菜单/启动失败及历史失败保留。

## SS08现有图证闭环裁决（最新，覆盖下方历史状态）

本轮只实读现有图并更新五永久文档，无代码修改、无补图、无构建/测试/发布、无终端脚本/进程启动。实际AnalyzeImage读取22张既有图，精确路径及逐图状态见Docs/WPF视觉图索引.md最新节（路径相对PrismCodingAgent）：
- A：`artifacts/bin/PrismCodingAgent.AvaloniaShell.Tests/debug/ShellScreenshots/Ss08PairedComposerThroughUserInput/zh-Hans/ac5dd313735e4455bc142e7b4dc6a614/`
- W：`artifacts/visual-normal/interaction-hover-final/ShellScreenshots/Ss08PairedComposerThroughUserInputAsync/zh-Hans/6cb09d5167d240b4b3993f7cf90409dd/`

V014转可接受微差：模型focus首项offline蓝；hover参考alternate灰/W浅蓝、首项仍蓝，不误标双选。尺寸边框布局近乎相同；选后均alternate，省略长度及W蓝焦点细边/A灰边微差接受。V015转可接受微差：focus默认蓝，hover高灰/浅蓝、默认仍蓝，不能标高已选；selected图均高且闭合，焦点细边差异接受。root实际有列表，MainWindow可为OverlayPopupHost，不由名称判缺；独立表面只比局部，不新增整窗合成门槛、不冒认锚点。

V031转可接受微差：循环/压缩/dotnet/Responses四对实际依次勾1/2/3/4项，白勾及框尺寸近乎相同；当前项参考较亮/W较浅且边缘较明显。末张四勾图第四项仍有交互强调，不把它记作全无hover，静态图不能严格拆分hover/focus。

本轮新增0、转可接受3；总55=34关闭16微差5开放0待复核，原50=34/16/0/0。剩余开放V051归档标题/V052卡外距描边/V053恢复按钮/V054退出正文/V055退出按钮；其他未审场景不计0。本轮不扩其他区域。

最新既有Avalonia SS08专项2过0败为交接记录，本轮未重跑；原WPF104/0与Avalonia562/0只作历史全量。命名空间/TFM/版本/只读生产参考与Cvte.Paint.Engine不变，所有历史失败记录保留。五文档同步后逐份回读；下方旧缺证与计数不覆盖本节。

## 交互及正常场景续审（本轮结束）

SS08已最小扩充双离线模型文件、模型/思考Home焦点和End选择、WPF真实HoverAsync、四开关逐个checked hover及四勾静态。点击后WaitAsync等待IsChecked防止SendInput尚未处理就读旧值；不放宽断言。早期两轮勾选失败及拒关清理失败保留，未发生SetCursorPos异常。生产仅局部Controls.xaml下拉焦点底及勾选/hover色与指示框焦点，不改变命令行为。

最终SS08 f59a1eb93e724c56a8da5217c74e394d=2/0/0、5.453秒，interaction-hover-final；此前推理公开模板/真实归档/SS08专项6/0/0、10.488秒，interaction-and-normal-focused。覆盖final-verification-current，最终WPF无筛选一次75ead4b15ed9428daa3663d0ab90121d=104/0/0、103.487秒，interaction-normal-wpf-full，计数据执行器摘要；Avalonia精确FullyQualifiedName!~Live一次562/0/0、89秒，TestResults/lindexi_DESKTOP-51A5UGG_2026-10-30_14_57_42_net10.0.trx。最终源码后未追加修改。

三轮交互及归档/退出AnalyzeImage结论路径见永久图索引。V014/V015/V031证据未全仍开放；新增V051—V055归档标题/卡/恢复、退出正文/按钮均开放。原50仍34/13/3/0，总55=34关闭13接受8开放0待复核。消息推理公开投影800x440不能冒认真实模型执行或整窗终审；工具/子代理/审批/图片/用量/通知/菜单/启动失败未两端同态终审。旧LSP/HTTP字符/鼠标79/83/集合修改失败保持开放，不能因全绿销项。亲自编码，无委派终端脚本安装；只读Cvte.Paint.Engine、命名空间TFM版本不变。

起点50=34关闭13可接受3开放0待复核；复用SS08最小增加模型/思考展开焦点和四开关勾选hover截图，真实输入、独立离线文件，无Execute或赋VM造图。消息/归档/对话框尚未终审。沿用final-verification-current，SetCursorPos异常立即停UI，历史失败不因绿销项。

## 主窗/顶栏/完整输入区复审（最新）

开始逐份读取五永久文档及实际27条描述，50=21关闭2微差27开放0待复核。真实键鼠使用既有Ss08PairedComposerThroughUserInputAsync及独立生产数据，不Execute或赋VM造图；编码亲自完成，仅AnalyzeImage图审，无终端脚本/安装/框架依赖增加。只改生产Styles/Controls.xaml局部NavigationButton字号14、ChatComboBoxItem选中#99C7EB、弹层不透明浅灰框#D9D9D9；未改命令、设置历史生产区、只读参考和测试断言。

覆盖同一artifacts/visual-normal/final-verification-current。SS08起点b9e87cd55c784374a57a739d39ed4061=2/0/0、3.957秒，main-composer-current；首修78a7c121c55e4ae88830fc9859f2689b=2/0/0、3.061秒，main-composer-fixed；最终7778123b7c6b4f14993d5447a7d3e36e=2/0/0、3.085秒，main-composer-final。图索引最新节列出中文01空/02两行/03首项selected+focus非hover及首修/最终配对图；V048首修未达，二修微差可接受，局部图不证明锚点/hover。

最终生产源码后WPF无筛选全量一次46b206f0a8c64fe2bb6707d46ea5f316=104过0败0跳、101.095秒，artifacts/visual-normal/main-composer-wpf-full，计数据执行器摘要非已读TRX；未见SetCursorPos失败。最终Avalonia精确FullyQualifiedName!~Live一次562过0败0跳、77秒，Code/Test/PrismCodingAgent.AvaloniaShell.Tests/TestResults/lindexi_DESKTOP-51A5UGG_2026-10-30_14_41_42_net10.0.trx。旧LSP默认读空Unicode44、32/167及HTTP字符/剪贴板/鼠标79/83/集合修改等历史失败不销项，不重跑洗绿。后续没有未验证源码更改。

逐项新关闭13：V001/V009/V011/V012/V013/V016/V017/V018/V021/V026/V027/V030/V033。新接受11：V002/V003/V004/V006/V007/V019/V020/V028/V032/V035/V048；理由见清单最新节，不由功能绿推定视觉。正式50=34关闭+13微差+3开放+0待复核；仍开放V014模型展开焦点、V015思考展开焦点、V031四开关勾选hover。消息/工具/用量、归档残差、正常对话框/忙态仍未逐场景视觉终审，不冒称三ID就是全部未审范围。五文档同步后逐份回读。

## V044/V045/V046正式收尾（最新）

亲自完成取证、测试、AnalyzeImage及五文档登记；无委派/终端脚本/安装，无Execute或赋VM造图。生产代码、命名空间、TFM、版本及只读生产参考不变。仅Avalonia既有截图测试修正滚动定位，保留原底部为instructions-models-bottom；覆盖同一artifacts/visual-normal/final-verification-current测试发布目录。

专项任务914bd0742b8d43beb9e8852162320cb8为6例5过1败0跳，12.946秒，artifacts/visual-normal/v044-v046-focused：英文CopyLspCommandThroughRealClipboardAsync默认剪贴板为空但Unicode长度44失败，原断言保留、不洗绿；中文LSP与代理/历史通过，未见SetCursorPos失败/清理污染。最终WPF无筛选全量只跑一次，任务0b3b191188e6409fbd43c0f4e7bb6579，104过0败0跳，102.695秒，artifacts/visual-normal/v044-v046-wpf-full；计数据专用执行器摘要，未冒称实读WPF TRX。

Avalonia初次取证专项2/0，旧06图实际滚过LSP；修正滚动后14_22_52专项2/0取得真正完整参考。修前14_16_18排Live562/0仅中间验证；修后最终精确FullyQualifiedName!~Live一次562过0败0跳、104秒，Code/Test/PrismCodingAgent.AvaloniaShell.Tests/TestResults/lindexi_DESKTOP-51A5UGG_2026-10-30_14_25_03_net10.0.trx。

正式图审：V044中文初始主/侧栏占位符合关闭；V045完整关闭代理保留勾选及既有四能力图符合关闭；V046新中文完整LSP空/真实反馈及指令/模型标题帮助卡节奏近乎相同关闭。精确路径见Docs/WPF视觉图索引.md最新节，仅视觉不代功能，不追像素/极端/严格语言。

精确50=21关闭+2微差+27开放+0待复核，剩余27；关闭集合见清单，微差V025/V050；开放V001—V004、V006—V007、V009、V011—V021、V026—V028、V030—V033、V035、V048。旧32/167、HTTP字符/剪贴板/鼠标79/83/集合修改和输入根因保持记录，当前全量绿不销项。五永久文档同步后逐份回读；只交付三项收尾，全部目标仍未完成。


## 输入失败定点诊断（仅本次切片）

亲自使用既有final-verification-current产物，仅运行审批ApproveThroughRealMouseWithoutToolExecutionAsync和历史Ss05InitialHistoryNavigationThroughRealInputAsync两个方法，内建en/zh-Hans各执行一次：分别2过/0败/0跳（1.884秒、3.433秒），任务8ee7cb9dd481494c89ace50e591e11f8、83e854218ced47ea9931cdd01e2b4108。真实鼠标/键盘及关闭断言均通过；审批为公开投影，不执行工具。结果目录artifacts/visual-normal/input-diagnosis-approval-run、input-diagnosis-history。首次参数不支持，仅显示帮助、未执行测试，随后按实际帮助改为精确--filter。无全量、委派、终端脚本、安装或杀进程；源码/命名空间/TFM/版本/参考均未改。

当前沙盒可交互，不能认定SendInput持续不可用或产品回归。旧首败ClickAsync:67对应SetCursorPos失败抛异常，尚未到SendInput；原全量TRX未拉回，本地读取记录路径不存在，已拉回目录未找到原始异常码，故NativeErrorCode、当时桌面权限/锁定/UIPI原因均未确证。本次TRX仍生成于任务目录外，计数依据执行器输出，未冒称实读TRX。源码确认审批finally的退出确认仍需真实鼠标，输入失败可中断清理；CloseWindows只Close而不确认，语言包装器追加清理失败且共享UI宿主继续使用，足以解释拒关/窗口累积/超时连锁的可能路径，不能证明所有后续失败同因。199记录=32成功167失败仍保留，不视为199独立用例，不由本次4过销项。

五文档同步；50=18关闭+2微差+28开放+2待复核不变。本次未图审、不新增视觉裁决；可继续V044/V045/V046有界视觉工作，后续若真实输入失败立即停止UI执行。旧首败根因/错误码及历史功能问题保持未决，整体目标未完成。


## 最终验证与正式裁决（本轮结束，覆盖下方旧批次）

本轮亲自执行，只修改五份文档，无生产或测试代码修改，无终端脚本/编码委派。命名空间、TFM、包版本及只读Avalonia参考不变。

当前源码Release win-x64非自包含测试发布成功：`artifacts/visual-normal/final-verification-current`（路径均相对PrismCodingAgent）。WPF无筛选全量任务d10ad4a3193045098bdf8edf0a10b434已结束但失败：执行器199记录=32成功/167失败/0跳，5分30.364秒，含动态窗口清理失败，不等同199独立业务例。结果`artifacts/visual-normal/final-verification-full`。首败ApproveThroughRealMouseWithoutToolExecutionAsync真实鼠标WpfInput.ClickAsync:67 Win32Exception，继而CloseWindows:92拒关、窗口数30、deadline超时及归档超时；根因未确认，未改代码或断言、不赋VM/Execute替代真实输入。不能沿用旧104/0作为当前通过。

TRX位于沙盒任务外`C:/lindexi/WinRemoteShell/TestResults/Administrator_EN-DEV-01_2026-10-30_05_32_23.1235821.trx`，未拉回，计数依据执行器摘要。首轮300秒任务59e901f68ff645e1af016c88042151fb无完成摘要，产物`artifacts/visual-normal/final-verification-results`保留；仅延长上限第二次完成但失败，不重跑洗绿。常规测试入口另因.NET10 MTP/VSTest兼容失败，未改SDK/配置。

Avalonia共享未改，本轮不重跑；引用本批`Code/Test/PrismCodingAgent.AvaloniaShell.Tests/TestResults/lindexi_DESKTOP-51A5UGG_2026-10-30_13_13_32_net10.0.trx`，Times及3519行Counters实际已读562过/0败/0跳，约53.517秒，既有FullyQualifiedName!~Live批次，不冒用12_50_36。

正式视觉裁决：V040分行关闭；V041徽标关闭；V042右对齐关闭（13:18:43最终图）；V043空路径行关闭；V044开放未达（主搜索及侧栏占位明显偏深，文案正确）。近乎相同而非像素级标准，实际AnalyzeImage路径见Docs/WPF视觉图索引.md本节。50=18关闭+2微差+28开放+2待复核，剩余30，不是19关闭；完整编号见Docs/WPF视觉复刻差异清单.md本节。

监督者接续：V044、V045完整复选框、V046文字层级/LSP高度留白及空/有反馈图证；归档正常卡字体/间距/操作/恢复搜索残差独立开放；其他模型思考展开/悬停忙态/消息工具用量/正常对话框未全审。当前输入/清理/超时失败，以及历史HTTP字符/剪贴板/鼠标79/83/ClearMessages→Dispose集合修改均不销项。本轮不修复、不追加代码避免再缺最后全量。五文档登记并逐份回读，本轮验证文档收尾，不代表产品全绿或整体完成。

### 以下为接续前记录（历史，已由上节覆盖）
仅收尾当前源码：历史14/0及V040—V044图审已有，最后LSP空反馈折叠已编译发布未跑。本轮亲自运行LSP/设置/历史专项、当前WPF全量、Avalonia精确FullyQualifiedName!~Live并图审中文LSP空/有反馈和归档卡。不扩设施、不委派、不赋VM/Execute造图；V045/V046未全验保留，历史失败不销项。
亲自执行V040—V044历史同态图审及最小生产修复，再续V045/V046。保留独立文件初始化和真实键鼠，不Execute/赋VM造图，不新增设施。开始50=14关闭+2微差+27开放+7待复核，剩余34，新增关闭0；旧104/0与562/0仅基线，历史功能失败及V039/V047状态保留。


## 设置切片最终已验证交付（覆盖下方待验及旧批次状态）

本轮没有新增生产或测试修改；亲自验证接续的SettingsView/ModelSettingsView和EmptyDisabledSettings版本，实际修改仅五份永久文档并覆盖发布。TemplateBinding本地化Tag无法转换→Binding Tag + RelativeSource TemplatedParent根因及当前正文12/输入13/关闭圆点/复制灰底/模型标签均经本轮验证。原断言、独立文件初始化、真实键鼠保留，无Execute/赋VM造图，无编码委派、终端脚本、设施新增或LSP重排；命名空间TFM版本/只读参考不变。

Release编译0警告0错误。EmptyDisabledSettings专项2/0/0，4.088秒，58084300ca6848b68efa699f46b60e35，artifacts/visual-normal/settings-focused；设置模型LSP专项12/0/0，39.938秒，69be1f688ea2478da1379ac69779ce18，artifacts/visual-normal/settings-focused-final。最终WPF全量104/0/0，99.763秒，0546b26fec1342e8b02c0fd0ddf10de0，artifacts/visual-normal/wpf-final；104包含空禁用双语言2例。计数据执行器返回，沙盒外C:/lindexi/WinRemoteShell/TestResults/Administrator_EN-DEV-01_2026-10-30_04_50_14.9988075.trx未拉回，不冒称已读。Avalonia精确FullyQualifiedName!~Live=562/0/0、54秒，原件Code/Test/PrismCodingAgent.AvaloniaShell.Tests/TestResults/lindexi_DESKTOP-51A5UGG_2026-10-30_12_50_36_net10.0.trx。

实际AnalyzeImage专项中文代理、完整指令/LSP卡、模型七字段，与正确中文参考同数据/启用态配对，英文参考已排除。确认占位/灰底/关闭圆点/复制灰底；V039/V047关闭；V045展示状态视觉子项通过但完整范围待复核；V046卡片完整结构子项通过，字重字号层级/LSP留白仍明显不同而未达，不围绕微灰度无限修改。完整图片路径见Docs/WPF视觉图索引.md同名节。50=14关闭+2微差+27开放+7待复核，剩余34。历史剪贴板/HTTP字符/鼠标79/83/ClearMessages→Dispose集合修改保持开放，不重跑洗绿。

Release win-x64非自包含覆盖artifacts/phase10/05-publish成功。最终验证后没有追加源码；五份永久记录同步并逐份回读。监督者可直接接V046文字节奏、V045完整范围及SS05 V040—V044，不扩大其他状态/高DPI/语言组合或历史归档；本设置验证切片交付不等于整体完成。

### 本轮开始时的准确未验记录（历史）

已读当前SettingsView/ModelSettingsView及清单。TemplateBinding本地化Tag无法转换为Text是真实占位根因，当前改为Binding Tag + RelativeSource TemplatedParent。正文12/输入13/关闭圆点/复制灰底/模型标签最后修改本轮尚未编译，旧102/0和562/0不代表当前源码。接着当前编译、EmptyDisabledSettings及设置模型专项、同态中文代理/指令完整卡/模型标签AnalyzeImage，最后当前WPF全量及Avalonia精确FullyQualifiedName!~Live，覆盖phase10/05-publish；最终仅文档。保留独立文件初始化、真实键鼠和断言，不Execute/赋VM、不重跑洗绿。50=12/2/28/8暂不变；历史失败独立开放，不扩设施、状态、语言或历史。

## 本轮设置有界修复：部分实现已验证，目标未完成

生产仅SettingsView.xaml设置局部模板/标签、旁路同行及指令右开关/MD图标；测试未改，全部命名控件与LSP保留。Release编译0警告0错误。真实键鼠专项10执行9过1败0跳、36.342秒，任务664315fe26aa4471a39702d08c4e5bbb；英文LSP复制默认剪贴板读取空、Unicode44，失败保留。最终正常WPF全量102/0/0、96.966秒，任务8229bc83234c4a60b3d791ea7130a8e5；Avalonia精确FullyQualifiedName!~Live=562/0/0，原件TestResults/lindexi_DESKTOP-51A5UGG_2026-10-30_12_22_24_net10.0.trx。结果目录artifacts/visual-normal/settings-bounded-focused和settings-bounded-wpf-full；WPF计数依据执行器返回，未冒称新TRX已读。

最终AnalyzeImage确认旁路同行与LSP完整；代理禁用灰底仍浅且无可见占位，指令输入截图外，沙箱状态/滚动未统一。V039/V045/V046不能完整关闭，V047未实改。本轮关闭0，50=12/2/28/8，剩余36；设置有界目标未完成，不能声称全部完成。发布覆盖phase10/05-publish成功。最后验证后仅五文档，无追加源码。历史失败不销项；先补当前设置再SS05历史V040—V044，不扩归档。

亲自执行设置代理/指令禁用字段与卡片节奏，不扩历史、不委派编码。保留全部命名控件，真实键鼠和独立配置，不赋VM/Execute造图，不联网安装。先编译后相关专项，最后当前WPF全量/Avalonia精确FullyQualifiedName!~Live，失败保留，发布覆盖phase10/05-publish。基线50=12/2/28/8，待最终图证裁决。

## 本次稳定恢复交付（2026-10-30，覆盖下方旧恢复状态）

SettingsView.xaml已按Avalonia真实卡片顺序补回完整LSP卡（代理之后、指令之前），恢复原InstallLanguageServerButton、CopyLanguageServerCommandButton、LanguageServerStatus及原安装/复制事件、本地化和PrimaryButton资源。代理NET图标/右开关保留，不启动新布局改动。本项目WpfSandboxAndLspTests仅在原真实复制断言后滚动反馈并额外100像素再拍图，不改断言、不赋VM、不执行安装或外部服务。

最终Release测试项目编译0错误、29条既有MSTEST0037建议。最终专项18/0/0、48.000秒，任务fd4b253d78234865af8cadaffd59881c，筛选WpfGeneralSettingsTests/WpfSandboxAndLspTests/WpfModelSettingsTests/WpfHistoryTests/WpfMainLayoutTests，覆盖设置/指令/代理/LSP复制及相关模型/历史/主布局临时修改。原件artifacts/visual-normal/lsp-recovery-verified/TestResults/Administrator_EN-DEV-01_2026-10-30_04_13_01.2050664.trx（相对PrismCodingAgent），Counters524已读。两次6/0仅中间取证；上轮12专项/102全量/562 Avalonia属前版，本轮未双端全量，不冒称当前全量。

实际AnalyzeImage中文顶部/代理与Avalonia参考，最终LSP整卡/按钮/命令提示/已复制反馈完整无裁切；首两次截图不足已仅改测试滚动补证。禁用代理白底/缺占位、绕过解释换行、字体/卡距仍有差异，未追加生产修改，图路径见永久图索引本次节。发布Release win-x64非自包含覆盖phase10/05-publish成功。

50=12关闭/2微差/28开放/8待复核不变，本轮关闭0。V039指令禁用、V040—V044历史完整同态、V045复选框、V046卡片节奏仍待复核，V047标签及其余开放保留。历史HTTP/剪贴板/鼠标79/83/ClearMessages→Dispose集合修改不销项。五文档同步逐份回读；命名空间TFM依赖版本及只读参考不变，无编程委派/终端/脚本。本次只完成稳定切片，整体未完成，由监督者继续派剩余，不扩历史归档。

## 历史恢复状态：最后修改未跑

SettingsView/ModelSettingsView/MainWindow及本项目WpfGeneralSettingsTests最后输入高度/历史搜索滚动修改尚未验证。前序WPF99过3败（代理/指令开关屏外）、Avalonia562/0不能代表当前源码。恢复编译与真实输入专项；滚动后UpdateLayout并依据公开可见命中状态等待，不盲延迟、不删断言、不赋VM/Execute冒充。V040/V043局部图评非完整关闭，50=12/2/28/8仅基线。最终专项/双端全量/正常图审/固定发布完成后再登记实证。

## 本轮进行中

基线50=12关闭+2可接受+28开放+8待复核。亲自核对实际两端设置/历史模板后局部调整；使用既有真实输入执行器，不赋VM造图、不改断言洗绿。先专项，再最终WPF全量及Avalonia精确FullyQualifiedName!~Live；失败原样登记，发布覆盖phase10/05-publish。

## 当前权威：设置字段视觉实际修复交付

亲自修改生产ModelSettingsView.xaml（局部正文/标签渲染、等宽列/12间隔、16×8箭头/圆角）与SettingsView.xaml（保存/首选字号），测试无修改，保留绑定范围空值及真实命令。不委派编程、不用终端脚本、不加依赖或改TFM/命名空间/只读参考。

真实键鼠模型专项4执行3过1败0跳、26.211秒，任务84d17c0aef034705922333c83d2096e1；英文MultipleServicesAndPrimaryModelPersistThroughRealInputAsync名称框屏外1314,1168，保留失败不重跑。Avalonia模型专项2/0，11_18_58 TRX。最终WPF全量102/0/0、96.312秒，任务a60ac85fc65f4b77b31e568c9ebd0a34；新WPF TRX在任务外C:/lindexi/WinRemoteShell/TestResults未拉回，计数据执行器原始返回，不冒称本地已读。最终Avalonia精确FullyQualifiedName!~Live=562/0/0，约89秒，`TestResults/lindexi_DESKTOP-51A5UGG_2026-10-30_11_22_27_net10.0.trx` Counters3515已读。

实际AnalyzeImage修前/专项后/最终全量中文配对：数值皮肤、首选占位和保存正常观看近乎相同，V036/37/38关闭；V047最终仍标签细/灰度差保留开放，不以初审或功能绿灯替代。50=12关闭+2可接受+28开放+8待复核。最终图在artifacts/visual-normal/settings-final-wpf-full/ShellScreenshots/OfflineModelConfigurationThroughRealInputAsync/zh-Hans/a0044e1903104f138ccb4acc070c3997/06-model-fields-bottom.png，参考完整路径见永久图索引本轮节。双方同值勾选焦点到底但上方锚点余差，不宣称精确同滚动。

构建0警告0错误，Release win-x64非自包含覆盖phase10/05-publish成功。历史HTTP字符、剪贴板、鼠标79/83与ClearMessages→Dispose集合修改仍开放，不因本轮全量绿灯销项。顶部下拉/沙箱开关/提示条仍明显不同；V039—V046与历史等未审保留。已同步回读永久清单/图索引/计划/矩阵/本README；完整逐号集合见永久清单当前节。

## 当前权威：设置模型批次最终图审及永久记录收尾（2026-10-30）

已亲自读取五文档、回读原始TRX并实际AnalyzeImage最终中文设置顶部/模型底部与Avalonia同状态图（另识别英文候选，不混用）。本轮仅更新文档，无生产/测试源码后改，不新增功能、不重跑全量、不重复发布；不委派编程、不执行终端/命令行/脚本或自行启动进程。最后SettingsView #F9F9F9后已有18/0与WPF102/0验证，Avalonia源码未改、保留561/1，不冒称双端全绿。

原件路径相对PrismCodingAgent，均已回读：
- `artifacts/visual-normal/settings-final-focused/TestResults/Administrator_EN-DEV-01_2026-10-30_02_56_34.9023454.trx`，Counters360：18执行18过0败0跳，约35.378秒。
- `artifacts/visual-normal/settings-final-wpf-full/TestResults/Administrator_EN-DEV-01_2026-10-30_02_58_23.8645867.trx`，Counters2127：102执行102过0败0跳，约1分36.633秒；图GUID87400bca058d4779a80a004f640177be在1322—1329行关联任务f497ead2419d46c4a8d6259866ee1e0e。不是同目录02_53_04旧101/1。
- `Code/Test/PrismCodingAgent.AvaloniaShell.Tests/TestResults/lindexi_DESKTOP-51A5UGG_2026-10-30_10_50_00_net10.0.trx`，Counters3529：562执行561过1败0跳，精确FullyQualifiedName!~Live，约1分15.162秒；该运行早于最后WPF背景修复，未重跑。

新开放功能缺陷AvaloniaInterruptionDuringLoopIterationShouldUseActiveRun：实际方法PrismCodingAgent.AvaloniaShell.Tests.ChatViewModelTests.InterruptionDuringLoopIterationShouldUseActiveRun，TRX106—118行InvalidOperationException / Collection was modified; enumeration operation may not execute，ClearMessages:958→Dispose:591→测试:287。本视觉批次不顺带修或重跑洗绿，独立于视觉50项。旧HTTP字符（同目录02_53_04中文HTTP→hTTP失败仍在）、模型屏外、剪贴板空/Unicode156、鼠标79/83均不销项；旧10/0、534/28、562/0不替代当前原件。

最终图裁决：页头浅灰静态未见聊天透底；数值横排/约38高/白底结构近似，但箭头仍小细、轮廓边框/列距有差。首选已是框内完整占位、无外标签，字面间距仍不同。七字段标签内容完整但字重紧凑/列距纵距未全对齐。保存按钮略窄，目视84×37对参考89×38。故V036/V037/V038/V047本轮关闭0；V038从待复核转开放，不盲用首修图、不把功能绿灯当视觉通过。双方同值/空数值/勾选/名称焦点一致但底部卡片锚点有余差；未审运行态及全页不计0。

50项核对：9已修关闭+2可接受微差+31开放+8待复核=50，剩余39；关闭V005/V008/V010/V022/V023/V024/V029/V034/V049，可接受V025/V050，待复核V039—V046，其余31开放。V039/V045/V046未完成全条目终审，历史V040—V044本批未审。完整逐号状态、最终A/B路径及结论见[永久清单](../../../Docs/WPF视觉复刻差异清单.md)、[图索引](../../../Docs/WPF视觉图索引.md)当前节；计划/矩阵/本README同步并逐份回读。

下一批SS05历史正常场景，同中文/任务会话/选中/滚动，审V040分行、V041徽标、V042操作、V043空路径、V044搜索占位，再区分全部/当前历史和归档。其他未审模型思考展开/悬停忙态/消息工具/对话框保留；命名空间TFM包版本及只读参考不变，忽略边界与严格语言切换。本批图审及五文档收尾完成，不宣称所有视觉缺陷已修；下方旧“当前”均为历史。

## 设置模型数值批次：磁盘阻塞，未完成

生产实改仅ModelSettingsView.xaml局部横排数值/38高/折线/限定标签/输入/模型复选框/透明模型分隔线；保留数值范围/空值/绑定提交与事件。测试WpfModelSettingsTests.ReplaceAsync刷新整窗布局，Avalonia既有模型图追加真实滚轮到底。未委派/终端/脚本，无版本/TFM/依赖/只读参考改动。
首修专项10/0/0、36s892ms（任务c735df8ed17a4f75af09d6471963786b），含空值/上下界/步进真实键鼠；Avalonia专项2/0。实际同态图审：数值结构高度接近，箭头边框灰底仍明显不同。最后再修灰底/细箭头并编译成功，但专项结果拉取磁盘不足，无最终图和计数，不能以首修10/0充当最终。最终WPF全量创建目录磁盘不足，无运行计数；Avalonia精确FullyQualifiedName!~Live实际534过28败0跳/562、44s，磁盘不足；覆盖05-publish同因失败，不能视为最新。未重跑洗绿，需释放磁盘后补齐最终验证/图审/发布。
当前50=9关闭+2可接受+30开放+9待复核，V036/V037/V047从待复核转开放，不关闭。V038—V046待复核；历史本批未同态审计，旧HTTP字符/模型屏外/剪贴板/鼠标79/83不销项。证据路径见永久图索引最新节；下方旧当前均为历史。

## 本批最终权威：下拉有界收尾，非全绿（2026-10-30）

最小生产修改仅Controls.xaml选中浅蓝黑字及弹层浅灰底；两端既有SS08统一中文culture=zh-CN（UI仍zh-Hans）和相同真实默认能力/离线配置，补selected/hover/focus，不改共享能力文案解析，不扩设置历史。先读09_58_01原件及实际图：资源表面蓝色但最终图浅蓝黑字，上批hover/focus未完成；本批双端首项选中与焦点True、hoverFalse已记录。

覆盖artifacts/phase10/05-publish成功。专项24执行23过1败0跳49s894ms，英文多服务模型鼠标屏外1304,1184；最终WPF无筛选102执行101过1败0跳1m36s840ms，中文真实HTTP请求HTTP变HThP；均未查明、不重跑洗绿、不弱化断言。当前原件artifacts/visual-normal/wpf-final/TestResults/Administrator_EN-DEV-01_2026-10-30_02_07_08.7432800.trx Counters2134实读，不拿旧TRX全绿替代。Avalonia SS08 2/0；最终精确FullyQualifiedName!~Live：562/0/0、1m22s，10_07_32 TRX，专用日志已读。此后不再编辑生产/测试源码。

最终实际AnalyzeImage中文空/多行/展开三对：前两组整体近乎相同停止微调；展开文案宽行高基本一致，但选中蓝偏浅青、外边框偏深仍明显待修V048。V049仅同态测试修正已关闭；V025/V050接受微差。台账逐项核对50=9已修关闭+2可接受微差+27保留开放+12待复核，27不是本轮新图审确认；未审页不计0。详见[永久清单](../../../Docs/WPF视觉复刻差异清单.md)与[永久图索引](../../../Docs/WPF视觉图索引.md)。下一批设置模型数值/历史正常场景同态；历史剪贴板/鼠标/79/83不销项。未委派/终端/脚本，命名空间TFM包版本/只读参考不变。


## 当前权威：第二批主窗/下拉实改验证，仍未完成（2026-10-30）

本批生产改Controls.xaml/MainWindow.xaml/ChatView.xaml：限定命名下拉模板、按钮灰度主色、顶栏几何、三点Padding与输入正文去重复内缩。真实ItemsSource/SelectedItem、焦点、禁用忙态与命令保留；不隐藏模型状态。两端现SS08追加点击展开、End/Enter选择末项及截图，WPF用既有CaptureSurfaceAsync捕Popup.Child，不新增设施。

开始47登记/35图证/5关闭30开放/12待复核；本批关闭V005完整三点、V008顶栏容器几何、V022卡片位置三项，新增V048弹层宽行高高亮、V049实际能力文案、V050三点位置色调三项。当前50登记、38图证、8累计关闭、30已确认开放、12历史待同态复核；未审不计0。最终AnalyzeImage实际比较中文1440x900/96DPI空/两行/展开/选中；按钮蓝灰、箭头/正文细基线仍不同，局部弹层图不证明锚点一致。

最终专项24过0败0跳45s512ms；首轮23/1英文模型鼠标屏外未查明保留。最终WPF无筛选102执行101过1败0跳1m37s653ms：ReadOnlyBodySelectsAndCopiesThroughRealInputAsync [en]默认剪贴板0、Unicode/data156；不重跑洗绿。最终Avalonia精确FullyQualifiedName!~Live重新562/0/0、1m16s（09_41_27 TRX）。新WPF依据沙盒工具stdout，不将本地旧TRX冒认新原件已读。发布覆盖phase10/05-publish成功，此后无生产/测试源码编辑。

最终图：artifacts/visual-normal/focused-final/ShellScreenshots/Ss08PairedComposerThroughUserInputAsync/zh-Hans/e98bfc9fc5784c8cb33cf86bec57f372/，01空02两行03弹层局部04末项。参考81669d…f880及完整路径见[永久清单](../../../Docs/WPF视觉复刻差异清单.md)当前节。计划、矩阵、清单与本README同步后逐份回读。历史剪贴板空值/鼠标/79/83、设置历史数值等12待复核及未审正常场景继续开放，不宣称全部视觉完成；命名空间/TFM/版本/只读参考不变，无编程委派/终端/脚本。

## 首批历史：正常视觉复刻重新进行中（2026-10-30）

明确撤回阶段9有界通过作为视觉复刻完成证据的宣称；下方功能回归及结构语义结果保留为历史。正常可见皮肤、字体字重行高间距圆角、图标颜色高亮、历史卡片分行/徽标/操作位置/空路径行/搜索提示及输入占位/发送箭头均属视觉验收问题，不再作为非阻塞精修。

逐项状态：[永久WPF视觉复刻差异清单](../../../Docs/WPF视觉复刻差异清单.md)。本轮实际图像确认35项、图证消除5项、仍开放30项，另12项历史已知待同态复核；全页审计未完，不将未审计计0。实际比较中文zh-Hans、1440×900客户区、96DPI、SS08相同真实状态。AnalyzeImage结论准确归属；不是亲眼目视或像素测量。不追高DPI/极小窗口/长路径大列表，不严格测试语言切换组合，不为图片查看器重构。

生产实改仅Controls.xaml、ChatView.xaml、MainWindow.xaml：输入区限定按钮/复选框模板、两种占位、发送箭头ContentTemplate（保持字符串Content及真实打断契约）、底部右对齐、模板尊重BorderThickness和主窗图标底板。专用发布覆盖phase10/05-publish成功；命名空间/TFM/包版本和只读参考不变。

真实输入专项：首修16执行14过2败为Content类型变化，已修且断言未改；二修16执行15过1败，中文HTTP请求文本字符不同，根因未查明，不拿后续绿灯销项。最终同源码WPF全量102过0败0跳（1m36s672ms），原件artifacts/visual-normal/wpf-final/TestResults/Administrator_EN-DEV-01_2026-10-30_00_54_41.5307645.trx；Avalonia精确FullyQualifiedName!~Live为562过0败0跳、退出0、1m13s（08_51_50 TRX）。本地WPF测试专用入口因.NET10/MTP与VSTest不兼容未执行测试，沙盒以既有MSTest可执行入口实际完成回归，没有修改SDK或测试设施。

实际空草稿双端修后图已AnalyzeImage逐区域比较，仍有顶栏/下拉皮肤/字体/按钮灰度等差异；功能绿灯不证明视觉完成。下一批先修主窗顶栏和输入剩余正常缺陷，再同态审设置模型、历史归档与消息输出。下方所有旧“最终/有界完成/微差保留”均为历史，不覆盖本节。


## 阶段10定点收尾：最终权威（有界收尾）
修前失败方法2/0；DataObject单原生Unicode读取实验专项2/0、复制/消息12/0，但全量100/2反证（中文菜单非文本、中文LSP空），已完整撤回，未留下新读取设施或未验源码。最终原读取器全量20-final-source-wpf为102/0/0、1m38s139ms，原始15_31_22 TRX第2111行回读。精确44字符内容、真实输入、恢复剪贴板及精确断言未弱化。默认GetText与Unicode是在同STA内多次独立访问，不是单内容快照；owner/序列稳定不能证明每次读取相同。生产SetText同步后反馈，未证实提前成功，未猜改生产；最终绿灯不销历史根因。
Avalonia精确FullyQualifiedName!~Live实际562/0/0、退出0、1m28s，23_27_03 TRX第3467行回读。最终05-publish一次覆盖后固定SHA256=ACCF5C5DE22CD2CCE140ECCD7A2BB779812B3CB7C0D54E8CC995A3C7D7050A37；21—24中英首次/再次四份证据同SHA、语言正确、同任务0→1、图标/确认退出/Dispatcher结束、退出0均读。入口Main+Application.Run、退出RaiseEvent，不冒称apphost鼠标；预置配置与最终全量真实键鼠保存恢复分开。CI仅静态、CrossPlatform既有构建；外部高DPI/在线/原生、鼠标/79/83及剪贴板根因继续开放。五文档之外生产测试最终无净修改，命名空间/TFM/版本/参考和持久输出不变，不委派/不杀用户进程。阶段10有界收尾，整体不全通过；详见摘要，下方为历史。

### 本轮开始快照（已覆盖）
原失败专项→最小稳定原生Unicode快照正确性修复→复制/消息→最终WPF全量/Avalonia精确FullyQualifiedName!~Live→一次覆盖发布固定SHA并核中英首次/再次恢复→回读文档。原TRX与clipboard诊断已读；默认和Unicode过去均有成功，不能称默认格式不支持。尚不报告新通过或历史根因修复。保持真实键鼠、精确文本和剪贴板恢复；不改持久项目输出。

## 当前权威：阶段10首批执行已收尾；整体未通过
先同步状态后亲自执行，无委派。中文再次恢复08-entry-zh-restored逐项SHA/zh-Hans/同任务/恢复1/图标/确认退出/Dispatcher通过。旧链SHA=B29158…E334；覆盖05-publish后13-final-published-identity为49CD6C…2E3F，仅英文首次身份通过，不混为同一二进制恢复链。是程序集生成Main+Application.Run，非直接apphost，确认由RaiseEvent非鼠标。真实键鼠另用11-settings-focused专项4/0/0，核模型/语言/代理/沙箱保存、同目录Open及关闭保留值，非恢复默认。
最终同源码Release自包含WPF全量102执行101通过1失败0未执行、1m36s546ms、TRX退出2；唯一CopyLspCommandThroughRealClipboardAsync [en]默认GetText空，UnicodeText长度44，未修未重跑。证据artifacts/phase10/12-wpf-final-full/TestResults/Administrator_EN-DEV-01_2026-10-29_15_14_32.0140957.trx第2126行。Avalonia精确FullyQualifiedName!~Live 562/0/0、退出0、1m24s，23_14_58原始TRX已读。CrossPlatform.slnx隔离Release实际构建0错36警告；临时Directory.Build.props输出配置已还原，未覆盖占用输出。CI仅静态未实跑，Windows需交互桌面/STA/隔离数据/1440×900及96DPI/剪贴板权限，不能由注释保证。
生产测试源码不变、最终验证后仅文档；剪贴板根因/鼠标/79/83不销项，直接apphost/外部高DPI/极限布局/在线/原生等未验。完整失败与发布尝试见artifacts/phase10/acceptance-summary.md，阶段10及全部目标不报全通过。下方为历史快照。

### 本轮开始快照（已覆盖）：阶段10首批收尾进行中
下方阶段10未执行为历史。已回读phase10/06-entry-en-restored和07-entry-zh入口证据，SHA一致，英文恢复1任务、中文首次0恢复，图标/确认退出/Dispatcher退出均存在。中文再次恢复及最终同源码全量待本轮验证；程序集生成入口+Application.Run不等于直接apphost启动。CI仅静态核读，runner未实跑。Release隔离输出避免占用，不终止用户进程，不改命名空间/TFM/版本/参考。真实键鼠配置恢复与预置入口实验分开记录；历史剪贴板/鼠标/79/83及高DPI/在线边界保持开放。

## 最终权威：阶段9有界完成；仅文档收尾
本节覆盖下方历史未完成/待审状态。本轮亲自读取真实产物，AnalyzeImage四次20张（SS03中英顶部/底部8张，SS09启用/关闭/再次Open对参考两语言12张）；SS07沿用交接已终审，其他七组保留，不冒称重审全部。无生产/测试代码、功能、发布、全量重跑、编程委派、终端/命令行/脚本/自行启动进程变化；命名空间/TFM/版本及只读参考不动。

最终已有执行：WPF artifacts/phase9/31-settings-final-full为交接stdout 102通过/0失败，原始TRX未回收，本轮没有独立重读WPF stdout；不拿28批TRX充当31批，不补造跳过/耗时或回收设施。Avalonia Code/Test/PrismCodingAgent.AvaloniaShell.Tests/TestResults/lindexi_DESKTOP-51A5UGG_2026-10-29_22_35_09_net10.0.trx第3467行本轮实读total/executed/passed=562、failed/error/notExecuted=0，既有日志精确FullyQualifiedName!~Live、退出0、1m23s。非新跑、专项不相加；测试源码之后未变按交接，本轮仅五文档变化。

SS03底部两端openai、Edited offline model、screenshot-offline-model、两数值空及仅工具调用选中一致。顶部参考多露出原显示名，编辑时点/滚动起点不同，不称全部同态；首选标签/占位、Copilot禁用外观/路径占位、数值框/皮肤/间距差异保留。无真正缺字或永久裁切，底图已完整展示模型末段。
SS09目录语言不是保存图语言：en目录保存图实际中文，zh-Hans目录保存图实际英文，pass2恢复原语言。WPF代理18888/绕过false与沙箱离线路径/12398均在关闭及第三次Open保留；参考代理18765→默认7890/绕过true，沙箱持续启用/12399，参考仅重进设置。不能将双方不同值、沙箱状态或“已启用”固定复选标签当错误；按实际勾选/禁用状态判断。缺完全同语言/同值/同沙箱状态参考，不声称像素一致或同样持久化链。
只读核WpfGeneralSettingsTests三次同目录Open、GUID隔离、真实输入、语言与代理/沙箱恢复断言；这不是本轮重新执行或凭截图证明交互。所有本轮路径见../../../artifacts/phase9/screenshot-index.md最终节。
十组结构语义/完整可读门槛已满足，阶段9有界完成。原生、高DPI、小尺寸/长路径长内容及在线未验，微差保留；历史剪贴板空值根因、鼠标可达性、79/83不销项。
阶段10未执行，仅交接：专用工具验真实发布入口启动/退出/故障窗口；独立目录真实保存后再次Open核配置/任务会话恢复；明确CI Windows交互桌面/STA/隔离AppData/96DPI/剪贴板权限，无条件明确未验；实改后先专项再一次双框架回归并分记真实来源；维护开放缺陷清单。禁止脚本/终端/命令行/自行启动进程和外部工具执行继续有效，不新增回收设施，详细任务见对齐计划最终节。

## 本轮开始：最后 SS03 / SS07 / SS09
已读五文件，先复用生产启动真实输入专项和独立AppData，核同态中英1440×900/96DPI，再实际配对图审。无代码变化不无意义重跑全量；若代码修改则专项、覆盖05-publish、最终双端回归。已有102/0与562/0非本轮新跑；历史空值/鼠标/79/83保留，不进10。

## 本轮最终权威：SS02 / SS05 / SS06 证据收尾
本轮仅文档与实际图审，不新增测试/代码/功能，不委派编程、不使用终端/脚本、不重跑全量或发布；最终源码保持交接无后改，命名空间/TFM/版本/只读参考不变。以下旧开始状态为历史。

最终WPF现有产物 `artifacts/phase9/28-navigation-final-full`，沙盒任务751c37df5090465e9b920fe523b31da4；本轮实际读原始 `TestResults/Administrator_EN-DEV-01_2026-10-29_13_54_18.2979899.trx` 第2107行：total/executed/passed=102、failed/notExecuted/error=0。不是沿用96，不是本轮新跑。Avalonia既有日志精确FullyQualifiedName!~Live、退出0、1m22s，原始 `Code/Test/PrismCodingAgent.AvaloniaShell.Tests/TestResults/lindexi_DESKTOP-51A5UGG_2026-10-29_21_54_38_net10.0.trx` 第3463行562/0/0已核读；专项不相加。路径相对PrismCodingAgent。

只读核三组生产启动测试：Ss02TasksCreateSwitchSearchThroughRealInputAsync、Ss05InitialHistoryNavigationThroughRealInputAsync、Ss06ArchiveSearchRestoreThroughRealInputAsync，独立GUID数据目录、同离线SS05模型配置。WPF有客户区1440×900/双轴96DPI断言；SS02真实新建/切换/搜索/清空，SS05历史/筛选/返回，SS06真实ArchiveBack点击等待IsChatOpen、再进归档、侧栏不匹配而主列表仍1项、恢复后当前任务ID断言；ArchiveBack实际绑定CloseHistoryCommand。以上为已有验证及本轮代码/报告核读，不冒称本轮重新执行。

实际AnalyzeImage五次有效调用30张/15对最终图片；一次八图调用失败不计。SS02四对、SS05六对、SS06五对均无可视结构阻塞，按信息可达有界通过。SS02目录实际为空，参考提示语不当地址；共同模型显示openai/SS05 offline model。SS05历史无重复新建会话、聊天中英新建入口保留；卡片元数据分行、无参考空工作路径行/搜索提示、徽标及操作样式差异记录。SS06返回可见且主体完整，侧栏搜索不影响主区卡片是共同语义，中文恢复终态对应。静态图不替代交互，独立GUID/时间不要求同值。
尺寸均1440×900像素；非空长路径、长内容、高DPI、小尺寸、参考逐图DPI未完成，不外推。字体/皮肤/间距/占位与菜单点号差异非像素通过。详见../../../artifacts/phase9/screenshot-index.md及acceptance-summary.md。
SS01/04/08/10保持已验；下一批SS03/07/09，不进10；历史剪贴板空值根因/鼠标可达性/79/83不销项。

## 本批开始：SS02 / SS05 / SS06
仅任务历史三组，亲自执行不委派编程；生产启动/独立AppData/真实键鼠/中英客户区1440×900及96DPI。同态专项和图审待执行，交接96/0、562/0不计本批。SS03/07/09只审索引留下一批，不进10，历史空值/鼠标/79/83保留。

## 当前批次最终权威：SS01 / SS04 / SS10 有界通过
MainWindow.xaml两处Delete的Fill祖先绑定未解析；新增生产菜单IsVisible/尺寸/Fill非空/危险前景一致断言中英0过2败确证，非Geometry或禁用态。改读自身继承TextElement.Foreground，保留原色值/Geometry/样式；修后菜单2/0/0（11s482ms）。无编程委派。
覆盖phase8/05-publish成功；22-final-focused菜单/布局/模型/SS08输入/启动恢复专项44/0/0（49s766ms）。最终Release无筛选96/0/0（1m30s347ms），沙盒f1b953bac70d44ffaff264dd2c5ad01f，23-final-full/ShellScreenshots；WPF计数来自stdout，仅回收图，不冒称本地核TRX。Avalonia Debug精确FullyQualifiedName!~Live 562/0/0（55s、退出0），21_18_32原始TRX/专用日志已回读。专项不相加；误用--filter-method未执行测试不计通过。
最终AnalyzeImage确认中英正常/禁用/归档Delete垃圾桶可见、末行完整，Avalonia参考确有该图标；SS01引导/手动添加及关闭后欢迎、SS04双端中英确认均结构语义一致且无缺字裁切，三组有界通过。SS08复验保留通过；皮肤/轻微间距非像素一致另记。精确图见artifacts/phase9/screenshot-index.md。源码发布后无再改；命名空间/TFM/版本/只读参考不变，无新增设施。
阶段9余SS02/03/05/06/07/09下一批，不进10；历史剪贴板空值根因/鼠标/79/83保留。下方执行中及旧结果为历史。

## 本批收尾进行中：SS01 / SS04 / SS10
交接首轮双方6/0；第二轮WPF10过2败为设置入口误作返回，BackButton修正已发布未复验。当前先核生产菜单接线，再三组及受影响模型专项，最后双端全量与双语图审。仅本三组，不进10，历史未决保留。

## 本批开始：SS01 / SS04 / SS10
亲自复用生产启动和真实输入测试，不委派编程。已补读SS08权威结论与结果；结果里的“结束同步回读”不是上轮工具证据，不追认。交接96/0、562/0非本批执行；本批图审/专项待核，未宣称通过，不进10，历史未决保留。

## 本轮最终权威：SS08有界通过
MainWindow删除迁移临时说明/调试ID及重复任务块，窗口使用既有WorkspaceTitleConverter保留任务/会话标题；ConversationStatus仍绑定完整StatusText但移顶部模型标签，换行/ToolTip保留错误反馈。RunOptionsPanel正常宽度与字号形成英文三加一双排/中文同排，三辅助按钮垂直居中；全部共享命令不变。WpfChatInputTests新增顶部反馈、标题可达及中英实际换行断言；WpfHistoryTests将旧调试/迁移占位断言改验重命名会话和当前任务窗口标题，原会话ID/归属/正文/新会话/存储断言保持。通知/滚动/压缩失败可见性断言未弱化。
Release覆盖phase8/05-publish成功；WPF SS08双语2/0/0、3s689ms；Avalonia同专项2/0/0、1s；输入历史通知10/0/0、19s602ms。最终WPF Release无筛选96/0/0、1m29s007ms，沙盒92574cc149ba4b76a6c169ac03d1e6a2，回收13-bounded-final-full/ShellScreenshots；计数来自stdout，仅回收截图不冒称核TRX。Avalonia Debug精确FullyQualifiedName!~Live最终562/0/0、53s、退出0、20_37_27 TRX。最终源码后仅文档变更，无失败重跑。
最终全量四对八图实际AnalyzeImage确认结构收敛、状态匹配、无明显缺字裁切，另最终中英压缩失败两图反馈完整且不盖配置，SS08有界通过，非像素一致。完整结果及精确索引见artifacts/phase9/ss08-final-results.md、screenshot-index.md。本节覆盖下方旧未通过。其余九组下一批、阶段9整体未完成、不进10；历史空值/鼠标/79/83保留。

## 本轮开始：SS08剩余结构收敛
保留真实键鼠、1440×900/96DPI、离线同态参数与业务断言；核实标题/状态位置和中英选项换行。先双语SS08，再输入历史通知，最终无筛选WPF全量与Avalonia精确FullyQualifiedName!~Live；覆盖既有05-publish，最终八图审。未执行不报绿，历史未决不销项，其他九组下一批、不进10。

## 当前最终：SS08结构实改，视觉未通过
顶部工作区/应用/模型/推理现归MainWindow命名域；能力/附件/发送停止仍在ChatComposer，NewSessionButton移至其卡外操作栏。WpfChatInputTests按真实归属定位并新增卡高110—140、顶部入口、卡内外分组及底边界断言；WpfHistoryTests定位新会话新归属，WpfNoticeWelcomeTests仍验日志命令/可见可用，本地化改验图标ToolTip，不启动Explorer。真实草稿/工作区/切换/四开关/附件粘贴预览移除/HTTP发送取消/历史新会话及滚动原断言保留。
覆盖phase8/05-publish成功；SS08初次2/0（3s489ms），最终相关专项10/0/0（19s277ms），最终Release无筛选96/0/0（1m28s084ms）；Avalonia Debug精确FullyQualifiedName!~Live 562/0/0（1m6s、退出0）。最终源码后仅文档变化，无测试失败或重跑凑绿。WPF计数来自沙盒stdout，本次仅回收截图，不冒称TRX已核。
AnalyzeImage最终四对八张同态图未通过整体结构：底部大配置已消除、卡高约122对130且无主要缺失裁切，但顶部额外信息/模型状态及英文四开关单排对双排仍为视觉阻塞。最终意见覆盖初步三图通过，不标SS08通过；其他九组后续、不进10、历史未决保留。详细证据见artifacts/phase9/ss08-final-results.md及screenshot-index.md。

## 当前最终：SS08严格同态场景通过
新增既有输入测试Ss08PairedComposerThroughUserInputAsync，真实生产启动及鼠标键盘、独立相同离线配置；双语空/多行1440×900客户区、96DPI断言、默认推理/编程、四开关false、无附件。Responses生产控件最小改CheckBox。最终Release专项2/0、无筛选全量96/0、1m29s285ms；退出确认遗漏已修，不把首次清理2失败隐去。覆盖phase8/05-publish。四对八张实际AnalyzeImage，无主要缺失重叠裁切；视觉布局未通过：顶部/底部配置位置、卡片高度、操作分组仍不同。欢迎不修；其他九组下一批，不进10，历史缺陷保留。参数/图/版本见artifacts/phase9/ss08-final-results.md及screenshot-index.md。

## 开始执行：SS08严格同态
双方既有场景最小扩展；生产运行时、真实输入、1440×900客户区及96DPI断言，同离线配置/草稿/选项、无附件。仅空/多行两组，待新图及图审；其他九组下一批，不进10，历史缺陷保留。

## 阶段9首批审计收尾（当前）
最新Avalonia精确FullyQualifiedName!~Live日志已回读560/0/0、退出0、1m33s；WPF04全量94/0为交接计数。摘要与十组实际用例/图索引已落盘于artifacts/phase9。SS08现有双方草稿/模型/选项/附件不同态，不拿投影夹具或不同态生产图判布局差异。最终六张生产原图AnalyzeImage已读取，英文1↔4、中文3↔2为1440×900但模型不同、DPI未逐图证明，仅有限可比；另两张test/demo为1424×861。六图欢迎第三文本块末尾Build new features／实现新的功能均完整，无真实裁切，不修WelcomePanel；18px未同态确证不修。已记录配置栏位置、Responses按钮/复选框、占位提示及英文选项换行差异，无确证缺字遮挡。首批严格同态输入未完成，不能报全部视觉通过；下一批仅SS08匹配语言/客户区96DPI/模型/草稿/选项/无附件，用生产启动、离线配置和真实输入，不赋VM。无生产/测试源码变化，不重复专项/全量或发布；复用phase8/05-publish不增设施/脚本。历史空值/鼠标/79/83保持开放，阶段9未完成、不进10。

## 阶段9开始
复用现有真实输入专项，先十组用例/原图审计，再主窗、模型设置、输入区有界对照。独立AppData，不Execute/赋业务VM替代输入，不外部启动、不联网；同语言/状态/内容尺寸/DPI才计可比。阶段9未完成，不进入10；历史剪贴板空值、鼠标及79/83保留。新证据见PrismCodingAgent/artifacts/phase9/acceptance-summary.md。

## 本轮最终：阶段8有界完成（覆盖下方历史）
唯一源码改动WpfNoticeWelcomeTests删除非公开Runtime路径断言，恢复CS1061；日志验证现有公开OpenLogDirectoryCommand绑定、可见可用与本地化，不打开Explorer。不新增可见性/InternalsVisibleTo/反射/测试API。已核共享Content/FullContent真实CRLF、分隔线及思考格式，保留菜单精确字面断言；真实鼠标两项复制、finally恢复真实剪贴板，无Execute/业务VM赋值冒充，无重试凑绿。
Release构建成功0错误；67-menu-log-focused双语4/0/0（4s572ms）；68-final-full无筛选WPF94/0/0（1m26s572ms），计数来自沙盒stdout、远端TRX未回收，专项不相加。Avalonia精确FullyQualifiedName!~Live本轮560/0/0，19_15_02原始TRX Counters已读。05-publish框架依赖覆盖退出0，不新增自包含副本/报告工程。最终测试源码之后只写文档，不追加测试。
完整C10/O01—O06矩阵已核：菜单/日志、欢迎/时间线/usage、全部消息模板与正文/推理/图片、工具/子代理/审批、通知真实HTTP重试、流式/长文/滚动有界验收通过；阶段8完成，不进9/10。WPF图片内置查看器为已说明平台差异，投影夹具不是实际工具运行。历史剪贴板空值根因、鼠标及79/83仍开放；外部打开/高DPI/全部在线组合为边界，不因此否定已实现功能。
AnalyzeImage实际审68最终双语菜单和日志入口四图：两项本地化文字、日志按钮及欢迎完整可见，无明显裁切遮挡或禁用外观；两菜单均显示Ctrl+C，不新增快捷键结论。静态图不证明复制/外部打开，动态断言提供复制与按钮可用性证据。详细图路径/矩阵/TRX见artifacts/phase8/acceptance-summary.md。

## 本轮开始：编译阻塞
WpfNoticeWelcomeTests读取非公开Runtime导致CS1061；先删除私有路径断言，保留公开日志命令绑定、按钮可用性和本地化，不打开Explorer。66菜单2/0不覆盖最新完整消息断言；按共享Content/FullContent精确核对后重新专项及最终全量，不Execute/赋业务VM冒充操作，真实剪贴板恢复，不重试空值凑绿。最终四文档同步待本轮执行，不进9/10。

## 当前切片同步：63/64交接与末尾验收
用户交接63欢迎/通知专项2/0、64无筛选WPF92/0、Avalonia精确FullyQualifiedName!~Live 560/0。当前仅找到01—04产物，63/64原始日志及最终图缺失，不冒称独立执行或图审通过。仅续作消息气泡复制正文/完整消息菜单与日志目录入口；复制须真实鼠标菜单、真实剪贴板恢复及精确内容断言，禁止重试凑绿。日志只验证绑定/路径/入口状态，不点击外部启动，不声称目录真实打开已验。阶段8最终验收待本轮，不进9/10；历史LSP剪贴板、鼠标、79/83未修保留。

## 历史当前切片收尾：真实未验状态
60-notice-focused通知双语2/0为交接，原始证据待核；最新ShowWelcome+三段共享欢迎文案已写入生产模板，但尚未构建验证。先补最小真实欢迎显示/发送后隐藏断言并保留通知HTTP重试语义断言，再构建及专项。之后覆盖05-publish、最终WPF无筛选/Avalonia精确FullyQualifiedName!~Live与双语欢迎/通知前后/真实Avalonia可比图审，均未完成。开放LSP剪贴板、历史鼠标、79/83，不深入、不以重跑当修复；不进9/10、不增测试基础设施。

## 历史续作开始：通知与欢迎
先真实按钮通知continuation本地HTTP专项，再按ShowWelcome真实空/预设/通知/对话状态验证欢迎内容与本地化；不Execute/直接赋业务VM冒充用户，不mock仓库业务。公开投影夹具明确边界，图审比较真实Avalonia参考。最终WPF无筛选及Avalonia精确FullyQualifiedName!~Live、覆盖05-publish及四文档回读待执行。历史56 WPF89/1共90、Avalonia560/0为交接，旧产物当前缺失；剪贴板/鼠标历史/79/83保留，不调查剪贴板，不进9/10。

## 本轮最终：正文滚动回归修复（覆盖以下历史）
52诊断双语0/2复现：内层高度+99后外层布局仍532，聚焦TextBox内ScrollViewer随后请求光标rect=0,0,11,16.51可见，外层-484到48。整体Text绑定替换重置光标是确证链路；不是ChatAutoScrollState主动回顶。生产新增MessageTextBox.wpf.cs，前缀追加使用AppendText保留光标，其他变更正常替换；正文模板绑定MessageText。没有拦BringIntoView、禁用焦点/键盘、设Offset、盲延时或重试。滚动测试仅增加内部/外部事件日志，原断言保留；共享/命名空间/TFM/包版本及参考不改。
Release构建0错误。53滚动双语2/0/0（3s044ms），54模型多服务2/0/0（15s931ms），55正文复制及相关输出24/0/0（18s332ms，正文复制2项包含其中）。56最终无筛选90项：89/1/0（1m25s888ms），已回读TRX Counters；中文CopyLspCommandThroughRealClipboardAsync精确预期44字符实为空，根因仍未明，不重试/不改断言/不增复制诊断。全量后无源码变化。
Avalonia精确FullyQualifiedName!~Live 560/0/0、1m17s、退出0；TRX Code/Test/PrismCodingAgent.AvaloniaShell.Tests/TestResults/lindexi_DESKTOP-51A5UGG_2026-10-29_18_26_48_net10.0.trx。覆盖05-publish成功、退出0。
AnalyzeImage审56最终双语上滚追加/工具尾部/正文六图：上滚第30—58行可读；工具末尾与图片四边完整，2:1圆形正常，顶缘第06行部分截断属视口；正文换行及中文行尾完整。静态图不证明复制/滚轮/位置保持，动态证据来自真实输入断言。
模型历史171本轮专项与全量未复现；已核相邻Context/Output输入及BringIntoView/布局同步路径，缺少历史失败坐标，不改模型源码、不宣称根治，历史鼠标可达性问题保留。证据52—56目录及精确截图索引见artifacts/phase8/acceptance-summary.md。复制根因未明、79/83保留；通知continuation/欢迎真实缺失下一切片，阶段8未完成，不进9/10。

## 当前51基线与滚动回归收尾（历史交接）
用户交接51无筛选WPF87通过3失败、Avalonia精确FullyQualifiedName!~Live 560通过；50复制专项4通过。当前未找到50/51原始产物，不冒称本轮执行或独立复核。双语PublicProjectionFollowsPausesAndResumesThroughRealWheelAsync正文追加后外偏移532→48；英文多服务WpfModelSettingsTests:171鼠标不可达。本轮亲自定位只读TextBox/焦点/RequestBringIntoView/内外滚动及布局事件，保留真实选择复制及输入，不删断言、不设Offset替代输入、不盲延时或重试。复制根因未明，仅保留精确内容断言。先滚动、模型失败、复制及相关输出，再最终WPF全量；生产资源修改后Avalonia精确FullyQualifiedName!~Live。双语最终图审、覆盖05-publish与四文档回读为收尾。通知continuation/欢迎仍缺真实功能，留下一切片；79/83保留，阶段8未完成，不进9/10。

## 当前复制收尾基线（优先于以下历史）
MessageText实际已为只读无边框TextBox；44-copy-focused双语正文和中文菜单图已找到。中文右键通过/英文Ctrl+C预期156实际空为交接，历史LSP空根因未决；最后正文选择器仅构建未全测。先真实STA读取默认Text、UnicodeText和DataObject格式，记录长度/序列/owner而非内容或密钥，不重试复制/不固定sleep/不改精确内容断言。仅复制收尾后专项→相关正文历史滚动工具图片→当前源码双端全量及实际图审。通知continuation/欢迎仍缺功能，本轮不扩、不进9/10，79/83保留。

## 本轮开始：正文选择/复制
先验证WPF生产MessageText模板的框架只读TextBox、换行/自动换行及真实剪贴板复制与恢复。真实参考Avalonia使用ChatOutput TextBox；通知与欢迎另按源码核对，未验不销项。历史88/0、560/0不冒称本轮结果；phase8历史产物缺失、剪贴板根因及79/83继续开放。

## 本轮最终：usage与任务菜单（覆盖下方开始记录）
仅WpfTaskMenuTests.cs第三次归档后补ApplicationIdle调度UpdateLayout并限定可见菜单，与首次查找模式一致；归档筛选集合已更新不等于模板视觉已生成，原133直接Single缺少此同步。无生产/共享改动、无固定等待/重试/删断言/预期变化；38日志缺失，历史根因不冒称独立复核。
Release构建成功。专用测试入口因.NET10 MTP/VSTest不兼容未执行用例，未改SDK；Windows沙盒运行MSTest程序：40任务双语2/0/0（11s432ms），41 usage双语2/0/0（1s388ms），42最终无筛选WPF88/0/0（1m23s143ms）。沙盒stdout非TRX，专项不相加，全量后未改源码。证据artifacts/phase8/40-task-focused、41-usage-focused、42-final-full。
AnalyzeImage已审42最终usage双语首次/累计四图，20/20/12/8→5/25/15/10完整可读，首尾上下无裁切、省略、遮挡。无数据隐藏、文本更新与24px边界断言通过；usage本切片验收通过，公开投影非模型执行。39原图缺失未复审，不推定历史Margin根因、不改生产。
仅WPF测试变化，Avalonia不重复，560/0为用户交接版本结果非本轮复核。36/37详细计数、38日志、39图缺失保留。剪贴板本次通过不销项，根因未决；79/83未修。四文档最终同步；阶段8继续，下一仅消息选择/复制含右键及通知continuation重试，本轮不新增功能/发布，不改命名空间/版本/TFM/只读参考。

## usage与任务菜单有界收尾（开始记录）
36—39用户交接：usage已生产接入；38-final-full WPF87/1，中文RenamePinArchiveAndRestoreThroughRealInputAsync在WpfTaskMenuTests.cs:133无匹配元素；Avalonia精确FullyQualifiedName!~Live 560/0。39 usage专项2/0，最后测试源码未全量；36/37计数未提供。当前工作区无artifacts/phase8、38日志和39截图，不能宣称本轮核实或图审完成。
只定位任务菜单命令/集合/视觉选择器，按证据最小修复，再任务单项、usage专项和最终WPF全量。不以重跑当修复，不放宽断言、不盲等。usage完整文字边界待AnalyzeImage；剪贴板根因未决、79/83未修保留。阶段8继续；下一消息切片选择/复制与continuation重试，不在本轮新增。

## 阶段8滚动交接收尾（当前）
上一轮34滚动/图片10/0，35最终WPF85/1，Avalonia精确FullyQualifiedName!~Live 560/0；本轮未重跑。英文LSP复制预期44字符实际空，Click已处理/焦点正常/断言前序列稳定，根因未明，19通过不是根治。滚动跟随/暂停/恢复、查看器边界上一轮已验证，现有34/35产物待回读细节。阶段8进行中，消息选择/复制、右键、通知continuation、欢迎/usage待源码核对，不进9/10，79/83保留。

## 历史：阶段8最后滚动切片：本轮开始
复用框架无关ChatAutoScrollState，只加WPF事件适配；真实SendInput滚轮、公开消息投影验证跟随/暂停/恢复与长内容、展开工具图片可达。查看器先记录公共尺寸及实际图像边界、比较整窗与旧内容截图，不预判生产裁切。先专项再最终WPF无筛选全量/Avalonia精确FullyQualifiedName!~Live，双语AnalyzeImage；覆盖05-publish。历史84/0、560/0不是本轮结果，当前历史摘要/产物缺失。阶段8进行中，不进9/10，历史剪贴板根因和79/83未修保留。

## 阶段8消息图片切片：收尾与证据边界（优先于以下历史）
本次只更新四文档，不改生产/测试源码、不重复全量、不发布、不自行启动进程或委派编程。28图片专项8/0、29无筛选WPF全量84/0为已执行交接：产物/截图已读，但本次未取得WPF原始stdout/TRX，不称独立核实计数。最后Avalonia专用日志及16:58:51原始TRX已核精确FullyQualifiedName!~Live，560/0/0、约1m1s、退出0。专项包含在全量，不相加。
WpfMessageImageTests共4个方法，经语言夹具形成8项：用户/助手/工具详情图片及无效图。生产模板加载共享CopilotChatImageItem公开投影，不执行模型或工具；真实鼠标按钮、OwnedWindows=1、Source非空、Stretch.Uniform、窗口内布局和放大尺寸、无类型名；Escape后不可见且OwnedWindows=0均为既有断言。本次读取源码不等于重跑，静态图不证明Escape。
实际AnalyzeImage审最终29双语消息6图、查看6图、回退2图、最终Avalonia参考2图，另审专项参考2图，共18张。消息图约240×120、2:1、圆形正常、文字/边界完整且无类型名；回退正文保留、图空白，不声称占位收起。查看图放大且文字/圆可见，但六图底边未完整呈现，不能记整图显示完整通过。截图器按Window.Content的ActualWidth/Height渲染，查看窗口Content是带Margin的BinaryImage；尚未实验证实是采集还是生产布局责任，不凭静态图改代码。外围黑底页头对比度低保留。
Avalonia MessageImageReferenceTests用真实ChatView模板普通/工具图片公开投影，最终TRX对应两图完整可见、2:1；不是完整用户/助手气泡，素材无蓝圆。其TemporaryImageViewer是临时文件+外部查看器，未运行；WPF复用内置800×600窗口，不能用附件预览图替代消息图或冒称两端查看器行为相同。
图片切片按限制有界收尾，查看窗口整图边界仍未证实，阶段8继续。下一最小切片仅长聊天滚动可达性、底部跟随、用户上滚保持，本轮不做、不进9。历史剪贴板根因未定、79/83未修。命名空间/版本/TFM/只读参考不变。精确索引见artifacts/phase8/acceptance-summary.md。

## 历史：阶段8消息图片有界切片：本轮开始
亲自接入生产消息模板，使用共享公开图片模型投影夹具（非在线模型/工具执行），复用附件内置窗口，真实鼠标打开/Escape关闭；等比例与无效图回退适度验证，不测试内部释放实现。先单专项再扩展，最终WPF无筛选全量/Avalonia精确FullyQualifiedName!~Live，覆盖05-publish并审真实输出截图。历史76/0、558/0为交接，当前历史产物缺失。阶段8继续，完整滚动另安排，剪贴板根因未定、79/83未修，不进9/10。

## 阶段8审批切片：最终验收（优先于以下历史）
审批测试恢复编译并有界通过：try/finally关闭夹具及真实主窗口并确认Windows集合移除；按钮按公开CommandParameter/本地化文字定位，审批卡片按可见标题父级定位，不再按圆角/DataContext匹配模板内部Border。保留布局、输入、状态、按钮隐藏且禁用、无输出断言，补CanRespondToApproval与窗口移除断言；真实鼠标，无反射/可见性/固定延迟/业务mock。
23审批4/0/0（3s514ms），24审批+工具/聊天+剪贴板18/0/0（16s500ms），25最终WPF无筛选76/0/0（1m15s812ms）；Avalonia精确FullyQualifiedName!~Live 558/0/0（1m17s，退出0）。覆盖同一05-publish一次成功，无新发布副本；WPF计数为stdout非回收TRX。最终回归后无源码变化，本轮只修改审批测试和四文档。
AnalyzeImage实际审25最终双语审批6图、长文2图及本轮Avalonia真实待审批2图：信息完整、决定后按钮消失、长文右缘留白无明显裁切，不精确数240字符、不以图证明鼠标/禁用/执行；外围深色页头低对比度保留，Avalonia未覆盖决定后图。MainWindow回调仅共享批准拒绝链路、无重复决策；公开投影无HumanApprovalTool/工具等待者，不实际执行工具或外部命令。英文中文状态为共享既有语义不扩改。
审批切片有界完成，阶段8仍进行中；旧20/21/22不是当前结果，历史剪贴板根因未定、79/83未修，消息图片/完整滚动待做。命名空间/TFM/包版本/只读参考不变。详见artifacts/phase8/acceptance-summary.md。

## 阶段8审批切片：恢复验收开始（历史）
WpfApprovalTests已补齐try/finally，Release构建成功；将精确定位真实公开可见审批卡片与按钮，保留状态/布局/禁用断言并验证窗口清理。审批专项通过后才跑工具/剪贴板和最终双端回归，审最新双语图与Avalonia参考；旧20/21/22不是当前源码结果。亲自执行不委派，复用05-publish；阶段8仍进行中，历史剪贴板、79/83、消息图片/滚动保留。

## 阶段8审批切片：本轮开始
使用真实生产模板及公开审批投影，真实鼠标按钮；无运行等待者/工具执行链路的决策夹具。先批准场景再拒绝及双语专项，最终WPF全量与Avalonia精确FullyQualifiedName!~Live、真实截图审阅。复用05-publish；历史剪贴板未根治、79/83未修，消息图片和滚动后续。

## 阶段8剪贴板调查：本轮最终（优先于下方历史）
原始复制专项15为2/0/0（3s123ms），未复现历史英文失败；不能声称根治。仅WpfSandboxAndLspTests.cs新增真实Click断言、剪贴板sequence/ownerPid/testPid与焦点及恢复日志，保存原截图目录clipboard-diagnostics.txt，无报告设施；原44字符精确断言不变，无固定睡眠、重试、Execute或生产修改。
16复制2/0/0（2s137ms）、17工具/聊天12/0/0（13s274ms）为中间结果；最终源码18复制+工具/聊天14/0/0（14s610ms），随后19 WPF无筛选72/0/0（1m14s432ms）。计数来自stdout非TRX，17尝试TRX仍落远端宿主，不冒称已回收。覆盖05-publish三次成功；最终全量后无源码变化。
19双语诊断已回读：真实Click已处理，active/focused/mouseOver=True，命令44字符；Click至断言序列稳定4117/4131，ownerPid=testPid=11864，恢复在断言之后。同步SetText后才设成功状态；本轮无未处理点击、异步未完成或外部剪贴板干扰证据，历史根因未确定。仅WPF测试变化，核对生产/共享输入/资源/项目未改，Avalonia不重复跑；历史556/0不充作本轮计数。
证据artifacts/phase8/15-clipboard-baseline至19-final-full，详见摘要。阶段8仍进行中；审批、消息图片、滚动及79/83保留，下一审批再消息图片，不扩资源测试；命名空间/TFM/包版本/只读参考不变。

## 阶段8剪贴板定点修复：本轮开始
亲自调查CopyLspCommandThroughRealClipboardAsync英文空剪贴板；先失败专项，再工具/聊天专项和最终WPF全量。检查真实鼠标消息处理、状态等待、焦点/滚动与剪贴板恢复，不加固定睡眠、不放宽断言。旧artifacts缺失，8/0、71/1、556/0仅交接。复用phase8/05-publish；仅WPF测试变化时核对共享未改可免重复Avalonia。审批/图片/完整滚动及79/83均不扩展。

## 阶段8工具投影续修：本轮最终（优先于全部历史）
MainWindow.xaml仅两处递归选择器由DynamicResource改为绑定父ItemsControl.ItemTemplateSelector，避免独立夹具窗口无法解析原窗口资源。Avalonia真实模板及公开Details.MessageItems、子代理MessageItems支持原测试语义；不是3展开器断言误解模型。未改测试/删断言/加延时，真实鼠标输入未改。
05-publish一次Release/win-x64自包含发布成功；13-tools-focused使用--filter FullyQualifiedName~WpfChatOutputTests，8/0/0、5s179ms。随后14-final-full无筛选WPF全量71/1/0、1m14s342ms：英文CopyLspCommandThroughRealClipboardAsync第58行预期44字符命令、实际剪贴板空；未修未重跑，不称全绿。计数来自stdout，未回收TRX。Avalonia专用测试精确FullyQualifiedName!~Live 556/0/0、1m39s、退出0，日志已回读。最终回归后无源码改动。
AnalyzeImage已审14最终双语8图：工具详情/返回可见，父子/父级内嵌套工具层级清楚，父折叠隐藏后代，最新Grid根容器长文换行且四边留白，未见明显裁切/缺字；不能精确数240个x，静态图不证明输入或流式。真实鼠标及折叠更新保持由通过断言证明。夹具明确公共投影非生产工具执行，模型无工具运行/成功/失败状态字段，HasOutputText只表示文本存在，不由返回推断成功。
旧12的6过4败、11 HTTP正文6/0及图审完整仅交接，原产物本轮缺失未回读。阶段8仍进行中；审批、消息图片、完整滚动待做，79/83未修；命名空间/TFM/依赖/只读参考不变。详见artifacts/phase8/acceptance-summary.md。

## 阶段8正文补证与工具投影切片：开始
本轮亲自补真实HTTP目标正文与长文布局断言/图证，再接工具/子代理生产模板；公共投影夹具非生产工具执行。使用真实键鼠展开，不Execute/赋业务VM。先专项再最终双端回归和双语审图；审批/图片/完整滚动后续，79/83保留。历史68/0原产物缺失不能重读，08专项6/0、Avalonia556/0不作本轮计数。

## 阶段8首切片收尾结果（最高优先级）
本轮只改四文档，无生产/测试源码变化，不重复全量。首步回读Avalonia精确FullyQualifiedName!~Live为556/0/0、退出0、1m3s；WPF03 6/0、04 68/0为交接，原目录缺失，不能称已回读或已审04。05发布当前未变源码，06错误筛选参数未产图不计通过，07核对入口；08用既有--filter执行WpfChatOutputTests与LocalHttpSendAndCancelThroughRealInputAsync，6/0/0、6s503ms，20图回收，计数来自stdout、远端TRX未回收。Avalonia现有样式补图专项4/0/0、555ms日志已核，不叠加全量。
AnalyzeImage实际16图：WPF模板公共投影夹具6图（非HTTP）确认双语推理折叠/展开、长x分行、真实空助手容器，不删消息；右侧贴边仍不能确认240字符无裁切。WPF生产回环HTTP6图确认错误摘要/详情和忙态可见，目标典型问答在视口下缘，不能冒称典型正文图通过。Avalonia样式2图、仓库现成输出2图仅有限可比，不是同场景HTTP，无同构推理/空助手图。未见确认必须修的缺字/绑定问题，未因此扩滚动。流式证明来自首事件显示/IsRunning断言后才发送完成事件，不来自静态图。
模板/空容器/运行错误有界通过；首切片典型HTTP正文与长文边界证据仍须补齐，阶段8继续。下一依次工具/子代理、审批、消息图片、滚动切片；当前这些模板未接，不能销项或用待发附件抵扣。79/83、TRX回收边界保留。命名空间/TFM/包/参考未改。详见artifacts/phase8/acceptance-summary.md。

### 阶段8收尾开始记录（历史）
首步回读Avalonia最新日志：FullyQualifiedName!~Live 556/0/0、退出0、1m3s，无需重跑全量。WPF03专项6/0、04全量68/0为交接；当前工作区未提供原始03/04目录和PNG，不冒称已回读/审图。使用现有离线设施核验，模板公共投影夹具与生产HTTP会话图分开，静态图不证明流式。保持真实空助手气泡，不扩工具/审批、消息图片或滚动；79/83及TRX回收边界保留。见artifacts/phase8/acceptance-summary.md。

### 阶段8开始记录（历史）
复用真实输入、独立数据目录、受控HTTP/SSE与既有截图设施；验证消息模板文本/推理/空内容及可见运行错误。禁止在线模型、启动工具、赋业务VM或Execute冒充用户。专项先通过，再WPF无筛选全量和Avalonia精确FullyQualifiedName!~Live；旧64/0、556/0只是基线。工具审批/消息图片/滚动增强后续，79/83和TRX回收边界不销项。

## 空间恢复后阶段7验收：本轮最终（最高优先级，取代下方历史状态）

唯一源码修改WpfChatInputTests.cs：两个辅助按钮Content使用?.ToString()与既有本地化字符串预期比较，修正首跑36-focused双语LocalizedString/string类型失败。未删断言/加延时，未改生产代码或赋业务VM/Execute冒充输入。最终34-final覆盖发布成功（同一目录，实际两次发布调用），随后37-focused真实回环400/无服务停止/忙态2/0/0，4s227ms；38-final-full WPF无筛选全量64/0/0，1m10s358ms；Avalonia精确FullyQualifiedName!~Live为556/0/0，1m22s、退出0。无后续源码修改，专项不与全量相加，不复用旧计数。

真实AnalyzeImage审38双语7图：无明显缺字/底部入口裁切，双语忙态灰态和恢复可辨，无服务提示可读；会话内部滚动视口下缘局部截断。400详情未在截图可见区，只有专项StatusText含受控拒绝/恢复断言，不声称可见错误图。

本机WPF run_tests在还原后因.NET10/MTP拒绝VSTest未执行用例，转专用Windows沙盒既有测试程序通过；35帮助运行回收缺目录失败。WPF TRX写远端宿主不在回收任务目录，计数依据本轮stdout而非已回读Counters；子目录回收实际仍带依赖副本，未脚本清理或新增报告工程。证据artifacts/phase7/{34-final,36-focused,37-focused,38-final-full,39-avalonia-result.md,40-validation-evidence.md,acceptance-summary.md}。

阶段7按矩阵有界完成；输入附件及C07入口已实现且最终全量通过。原生图片对话框未自动化/全联网组合是边界，双端原生目录选择无入口另列非参考需求；79/83仍未修未销项，空白助手气泡留阶段8。本轮未实施阶段8，下一建议消息文本/空内容与可见状态反馈语义核对；命名空间/TFM/包版本/只读Cvte.Paint.Engine不变。

### 本轮开始记录（历史）

亲自核对现有LocalHttpSendAndCancelThroughRealInputAsync真实输入专项：独立GUID数据目录、回环HTTP、无服务停止提示、压缩400失败/恢复、忙态禁用。先专项再WPF全量与Avalonia精确FullyQualifiedName!~Live，双语截图真实审阅；当前无新通过计数。旧artifacts/phase7未提供，不能使用旧发布及64/0、556/0结论。仅必要一次发布，不加延时/删断言，不Execute或赋业务VM模拟输入，不在线压缩或启动LSP/外部工具。阶段8不实施，79/83不销项。

## 阶段7最后最小功能切片：本轮结束（最高优先级）

生产仅ChatView.xaml补两个独立按钮，复用共享命令/本地化/CanExecute与CanCompressConversation，WrapPanel换行，新会话保留主窗口。WpfChatInputTests扩既有HTTP真实输入方法：无LSP停止提示、最小窗口截图、真实点击压缩/回环POST、受控400失败及忙态禁用/恢复。没有业务VM赋值或Execute，没有启动LSP/工具或在线压缩；未加依赖/架构/改TFM版本。

最终源码发布artifacts/phase7/31-auxiliary-final成功。32沙盒回收整个目录磁盘不足；33仅回收ShellScreenshots仍失败，无PNG/可信测试统计。随后专用测试的专项、最终WPF全量和Avalonia精确FullyQualifiedName!~Live均因NuGet还原临时文件磁盘不足失败，未进入测试，不能称专项通过、全量通过或用旧64/0、556/0代替。无本轮AnalyzeImage结论，需空间恢复后先专项再双端全量/双语图审。发布之后没有源码追加。

阶段7入口缺口已补但验收未完成，尚不可标有界完成；79/83未修未销项，空白气泡仍阶段8。下一阶段8建议仅文本/空白气泡输出呈现，当前不进入。详见phase7摘要。

### 本轮开始记录

本轮亲自接入独立手动压缩/停止语言服务入口，复用共享命令及本地化；真实键鼠、不Execute/赋业务VM冒充输入，独立GUID数据目录，不读取个人配置。停止在无服务状态验证提示；压缩仅受控离线/绑定/可用性，不在线压缩，不启动LSP/工具。先相关专项，后最终WPF全量及Avalonia精确FullyQualifiedName!~Live，双语AnalyzeImage审图。无终端/脚本/自行启动进程，无编程委派。历史64/0、556/0、4/0不当本轮结果；79/83未修，空白气泡阶段8。

## 阶段7当前切片最终文档收尾（优先于历史结果）

本轮只亲自核对源码和更新四文档，不改生产/测试代码、不扩测试、不重跑，不使用终端/脚本/自行启动进程，不安装、不在线请求、不委派。旧phase7摘要和原始运行产物不在当前工作区，本轮补建artifacts/phase7/acceptance-summary.md；不冒称重读缺失原件。

- 已核验交接：28-attachment-final-full WPF64通过/0失败原始TRX已核；Avalonia精确FullyQualifiedName!~Live 556通过/0失败原始日志已核。最后仅测试查看器截图目标改为viewer.Content，30-viewer-focused 4通过/0失败，生产同28。不得称最终测试源码已全量通过；专项不叠加全量。
- WpfChatInputTests现有真实输入：Enter换行、模型/能力/推理选择、路径输入应用、四开关点击及共享属性断言、Ctrl+V系统图片/文本回退、缩略预览/移除、设置与任务往返草稿/附件恢复、内置查看器打开/图片Source/Escape关闭；不把全部开关隔离/重启或选项效果组合称为已专项验收。
- 既有HTTP方法实际接收POST /v1/chat/completions，核文本及image_url的data:image/png;base64前缀，解码字节等于实际粘贴附件；SSE回复显示，第二请求忙态禁模型/推理并停止恢复。是受控回环真实协议载荷证据，不是仅附件计数，更不是在线图片理解/Responses效果。本轮不执行任何HTTP请求。
- 真实AnalyzeImage已完成；本轮不重复或冒称新审图。WPF附件查看器为拥有Owner的框架Window/BinaryImage，可Escape关闭；Avalonia待发附件仅缩略预览/删除，消息图片则TemporaryImageViewer写临时文件并启动系统外部查看器。未验证启动外部程序，也无需为一致性启动；附件查看不等于阶段8消息输出实现。

### 功能缺口与验收边界

原生图片选择已接AddImageButton/OpenFileDialog、多选扩展名过滤、读取解码及错误通知；未自动化系统对话框是验收边界，不再列为缺功能。工作区原生目录选择入口实际不存在（Avalonia也只有路径输入/应用），单列待实现需求，不能称已完成或仅未自动化；非参考新增入口不扩大本阶段阻塞。插话复用动态发送按钮和共享SendAsync/控制器，入口已存在，实际运行中插话未专项；不要求另造按钮。压缩能力入口存在，但参考独立CompressConversationButton和StopLanguageServerButton尚未接入WPF，这是实缺功能。新会话MainWindow入口已存在。IME/拖放及通用发送后自动Focus未有对应参考契约，不新增阻塞。

**阶段7当前输入附件切片有界通过，整体未完成。** 下一最小范围仅接入独立手动压缩和停止语言服务WPF入口，复用共享命令及忙态，核对与已有新会话的布局并做必要离线输入验收；不启动实际LSP/工具、不在线压缩，本轮不实现。未逐项联网、截图方式差异或原生选择器自动化缺失不阻塞已实现部分，但不能将两个缺失入口改列边界。历史79/83恢复超时未修，空白气泡阶段8；命名空间/版本/TFM/参考保持不变。完整范围矩阵及证据口径见计划、矩阵与phase7摘要。

## 输入附件收尾切片：开始（本节优先于历史）

已回读最新Avalonia精确FullyQualifiedName!~Live原始日志：556通过/0失败/0跳过、退出0、1m25s。不因文档收尾重复全量；若生产修改则重新专项、WPF全量和Avalonia精确离线回归。亲自检查现有真实输入/HTTP设施及双语截图，不委派编程、不外部启动图片查看器。交接WPF64/0、附件2/0及聊天4/0待核对。79/83未修、空白气泡阶段8。

## 阶段7第二有界切片：开始

复用真实输入、截图及GUID离线数据，不Execute/赋业务VM冒充用户；真实剪贴板在finally恢复。先附件/开关往返单场景，再扩HTTP快捷发送忙态；不测试内部释放、不新增执行架构、不启动外部进程。最终WPF全量及Avalonia精确FullyQualifiedName!~Live、双语AnalyzeImage与可比参考核对。系统图片选择难自动化则明确未验。历史64/0、556/0非本轮结果，79/83恢复超时未修；phase7旧摘要未提供，空白气泡留阶段8。

## 定点解阻最终：本切片有界通过，阶段7整体未完成

仅WpfStartupRecoveryTests等待正文及公开OpenSessionCommand.CanExecute恢复，不删断言、不改预期、不猜延时。真实选中先刷新正文，随后await工作区，最后更新摘要/IsCurrent；旧测试在操作完成前断言，修等待契约而非改共享业务。无反射/可见性/架构变更，命名空间/版本/TFM/只读参考不变。

同一11-recovery-final Release/win-x64自包含产物，先12恢复专项2/0/0（2s562ms），再13聊天专项4/0/0（7s049ms），最后14 WPF精确FullyQualifiedName!~Live为64/0/0（1m06s423ms）；Avalonia同筛选556/0/0、58s、退出0，原始日志已回读。计数不相加。WPF TRX仍在远端宿主未回收，不冒称Counters；完整路径见artifacts/phase7/acceptance-summary.md。

实际AnalyzeImage审14最终双语恢复/停止四图：恢复正文可读无明显裁切，停止后空白助手气泡确认仍在。Avalonia助手外层没有空内容隐藏条件，内部文本HasText才隐藏；不擅改共享消息或平台外观，阶段8输出处理，不无限阻塞。历史79/83恢复超时仍未修、不判同因。旧08-final和摘要未带入工作区，未冒称读取。四文档开始结束更新回读，验证后未追加源码。下一阶段7切片建议现有剩余输入开关和忙态/草稿隔离真实输入专项，不扩图片。以下旧结论仅历史。

## 历史：定点解阻开始

亲自执行，复用现有公开API/真实存储/输入与截图设施，无反射或可见性/架构修改。恢复测试原等待仅证明正文出现，尚未覆盖工作区切换后的摘要与IsCurrent更新；拟增加公开OpenSessionCommand.CanExecute完成契约，保留全部断言，不猜延时。历史79/83超时另列未修。之后恢复专项、聊天专项、最终WPF全量和Avalonia精确FullyQualifiedName!~Live及真实图审。交接计数非本轮验证；当前缺既有artifacts/phase7摘要，不冒称已读取。阶段7未完成，不扩图片工具。

## 本轮最终：阶段7首切片专项通过，最终验收不通过；阶段7整体未完成

最终08-final Release/win-x64自包含发布成功。09-final-focused真实输入双语4/0/0（7s244ms）；10-final-full精确FullyQualifiedName!~Live为63/1/0，共64（1m09s190ms），WpfStartupRecoveryTests.RealStartupRestoresTaskConfigurationAndMultipleSessions [zh-Hans]第82行item.IsCurrent失败，保留未修未重跑。Avalonia本轮精确同筛选556/0/0、1m26s、退出0。07先跑HTTP2/0；06参数错误未执行。不叠加专项和全量。

本轮实改WpfChatInputTests既有草稿测试：真实选择模型/能力/推理，输入独立工作区路径并应用，设置及任务草稿往返断言；不Execute/赋VM冒充输入，无新增架构。HTTP使用回环随机端口外部协议服务，真实POST/SSE回复正文、忙态停止通过，未在线调用或业务mock，未断言socket EOF。生产/共享/版本/TFM/只读参考不动，最终源码保持08，不追加未验证修改。

AnalyzeImage审10最终WPF中英10图及既有Avalonia多行输入1图，无明显裁切遮挡；停止后空白助手气泡未处理，仅比较同类草稿可比部分，无HTTP忙态对应参考。原始WPF TRX输出到远端C:\\lindexi\\WinRemoteShell\\TestResults而未回收，不冒称读取Counters；运行输出、真实截图目录和Avalonia本地TRX索引详见artifacts/phase7/acceptance-summary.md。四文档已开始/结束更新并回读。

历史79/83恢复偶发超时仍未修，与本轮IsCurrent失败区分；重跑不是修复。本切片专项通过不等于最终全量通过，更不等于阶段7完成。图片选择粘贴预览、原生输入/目录对话框、完整工具及全部开关效果后续验收；只读正文非阶段8输出完成。以下旧“最终/当前”均为历史。

## 历史：本轮开始回读

已亲自运行05-http的发送/取消专项：07-http-focused双语2/0，真实本地HTTP请求及回复正文、忙态禁模型/推理、停止恢复通过，尚未最终回归。06无效筛选未运行，不计测试结果。04草稿隔离交接2/0，接下来补实际选项/工作区入口及最终全量/审图，不扩图片工具。79/83未修。

仅复用既有真实启动、WpfInput、独立数据目录与截图设施；先真实输入专项再扩展，本地HTTP替代外部模型服务，不替换仓库业务、不新造执行器。最终全量及双语视觉后记录准确范围，图片输入/工具交互暂不验收。阶段6的60/0、556/0仅基线；79/83恢复偶发超时未修。

## 最终权威结果：阶段6完成（功能实现与有界离线验收）

本轮只完成证据/视觉/文档收尾，亲自回读29对应30/31原始报告与代码，不重复全量、不改生产/测试源码、不新增内部测试架构、不进入阶段7。30-input-focused/TestResults/Administrator_EN-DEV-01_2026-10-29_02_54_49.1579035.trx Counters为total=4/executed=4/passed=4/failed=0/notExecuted=0；31-input-final-full/TestResults/Administrator_EN-DEV-01_2026-10-29_02_56_08.2707396.trx为60/60/60/0/notExecuted=0，路径相对artifacts/phase6。Avalonia最后原始日志明确FullyQualifiedName!~Live、退出0、556通过/0失败/0跳过（53s）；原日志TRX路径已记录于摘要，不冒称实际读到该TRX。

专项并非新增4个方法：WpfHistoryTests.GlobalHistorySearchOpenOwnershipAndReturnThroughRealInputAsync和WpfTaskMenuTests.RenamePinArchiveAndRestoreThroughRealInputAsync均为既有[TestMethod]，扩入管理行为；WpfTestClassAttribute.ExecuteLanguagesAsync及ExecuteAsync按en/zh-Hans展开，原始Results正好四个Passed，两项TestDefinitions。因此专项4已包含于60，不能报64。覆盖取消保留原标题、保存store落盘/重载、非编辑双击、非空新建/空会话复用、删除当前项替代/store删除、存档侧栏行/菜单恢复及删除、任务删除历史保留及存档页删除。真实输入而非Execute/赋业务VM；数据准备使用生产store，不能将其称为用户输入动作。

本轮AnalyzeImage实际审最终WPF12图与既有真实Avalonia4图，未发现必须修复的缺字/明显裁切/覆盖/错误状态。无同动作参考的编辑取消删除新建据参考源码与输入断言说明，不造假补图；存档搜索WPF主区有模型配置弹窗，仅比较侧栏，不能冒称整页同状态。独立菜单137×55/141×55非整窗。英文替代项“新会话”源自共享CopilotChatSession默认标题，未修改只读参考。精确GUID、文件名、计数/时长口径与所有边界见artifacts/phase6/acceptance-summary.md。

阶段6入口完成，完整聊天输入/工具仍未完成；草稿/选项WPF用户隔离随阶段7接入。79/83偶发超时保留未修未销项，通过不代表根治；新归属跨重开、全部忙态/故障、菜单锚点、高DPI/极限布局、读屏与真实外部集成未全面验收。命名空间/版本/TFM/参考不变。以下所有旧“当前/待补”仅历史，本节覆盖。

## 历史中间状态：最终产物核实与审图进行中

已找到29-input-final、30-input-focused、31-input-final-full，源码已扩展会话与任务管理真实输入场景。本轮待核实原始报告计数和双语最终图，不把交接4/0、60/0、556/0直接冒充亲自核验结果。不扩功能、不新增测试架构、不进入阶段7；79/83偶发超时保留未修。下文旧状态为历史。

## 历史：最后用户入口专项开始

先会话标题保存取消/删除新建/双击，再存档侧栏双入口与任务删除历史保留。复用真实存储、GUID离线目录与既有输入/截图设施，不Execute/赋业务VM。最终版本重新发布、单项通过再扩展、WPF全量和Avalonia精确FullyQualifiedName!~Live后审双语图。阶段6尚未完成；79/83偶发超时未修。

## 当前最终：阶段6历史读取切片有界通过；阶段6整体未完成

本轮最小修正MainWindow.xaml和中英WpfSliceUnavailableText：移除可用导航错误ToolTip及全局过期占位，在正文标题下保留准确只读/聊天输入及工具尚未实现说明。WpfHistoryTests追加实际提示文本/导航无错误ToolTip断言；不Execute或赋业务VM代替输入，不把只读正文当完整ChatView。

最后源码20-history-notice-final Release/win-x64自包含发布成功；21历史专项双语2通过/0失败/0跳过（5s226ms）；同产物22最终WPF精确FullyQualifiedName!~Live为60/0/0（53s916ms）；最终Avalonia同筛选556/0/0（1m3s，退出码0），均本轮新跑。测试后未再改生产/测试源码。22最终全量中英文正文/列表/搜索空态6张新图已实际AnalyzeImage，未见旧占位或明显裁切遮挡，详细GUID及证据见artifacts/phase6/acceptance-summary.md。

历史专项覆盖GUID独立真实存储、全局/任务Id筛选、标题搜索、无匹配/清空、打开具体SessionId及正文、归属当前任务、返回保留会话。列表括号是WorkTaskId而非SessionId；关联以测试具体Id断言为准，不凭不同字段图像误判。归属变更跨重开未专项；既有多任务/多会话恢复及任务改名/排序重开测试最终通过，不冒称OS重启。

阶段6原计划整体核对见矩阵顶部。下一有界切片是真实缺失功能：H03标题编辑/保存/取消、H04删除/新建会话、H02非编辑行双击、T02/T06存档侧栏搜索结果及恢复/删除双入口；复用共享命令，补双语真实输入/持久化验证，已有任务/存档删除实际行为一并专项。不以测试可见性或截图限制隐藏这些缺口。聊天草稿/选项的WPF输入隔离随阶段7接入验收。79/83偶发恢复超时未复现、未修、未销项；60/0非根治。高DPI/极限布局、外部服务留最终阶段。命名空间/TFM/版本/只读参考不变。以下旧状态仅历史。

## 历史：阶段6首切片有界通过，阶段6整体进行中

最后源码10-source-final发布成功；11真实任务菜单双语专项2/0/0（6s038ms）；同产物12-source-final-full精确FullyQualifiedName!~Live为58/0/0（49s624ms），TRX已回收并检索Counters。交接WpfMainLayoutTests的ActivateWorkTaskCommand限定已验证；09旧56/2非最后源码结果。本轮未改生产/测试源码，Avalonia交接本轮556/0按版本沿用不重复；新跑既有截图专项4/0生成真实参考。

最终双语独立Popup菜单、改名置顶、存档侧栏搜索空/恢复空态、重开及主布局真实AnalyzeImage，与Avalonia对应场景比较无必须修正的明显裁切/错误状态。独立菜单175×99非整窗，重开图片1424×861非1440×900；改名后不冒称编辑中，存档空不冒称恢复动作过程。实际鼠标键盘、同目录重开断言保留，不Execute/赋业务VM。详细路径/TRX/未验边界见artifacts/phase6/acceptance-summary.md。

79/83偶发恢复超时仍未修，通过不构成根治。下一历史会话切片为列表/搜索、打开与任务归属、返回/空态，尚未实施。本轮不扩历史页面。以下收尾前状态为历史。

交接07-persistence-final生产、08双语任务菜单专项2/0，Avalonia本轮精确FullyQualifiedName!~Live为556/0。09全量56/2因布局测试按钮不唯一；最后WpfMainLayoutTests增加ActivateWorkTaskCommand匹配尚未验证。当前源码需重新发布、专项和全量；最终图需与真实Avalonia同场景比较。历史79/83偶发恢复超时未修。阶段6整体进行中，不扩历史页面。

开始探索真实Avalonia任务菜单/存档视图及共享VM。最小实现WPF菜单、重命名/置顶/归档/恢复与依赖入口、搜索空态。禁止Execute或赋业务VM冒充输入；菜单Popup独立截图，先单场景再扩双语及必要持久化，最终双方回归及真实图片分析。历史79/83恢复超时未修，不宣称所有测试稳定。

## 当前最终：阶段5功能实现与有界离线验收完成

完整逐项入口/命令反馈/测试/边界见Docs/WPF与Avalonia功能界面验收矩阵.md顶部，产物见artifacts/phase5/acceptance-summary.md。本轮补SettingsView公共IsBusy进度/保存禁用、ModelSettingsView忙碌禁编辑，现有WpfSandboxAndLspTests仅追加实际绑定契约/空闲状态断言，不新建测试设施。保存防重入仍由既有SimpleAsyncCommand负责；未注入保存故障或控制忙碌持续时间，不声称已验全过程。

81-busy-final专用Release发布成功；82-busy-focused双语2/0/0，2s335ms；83同产物全量55/1/0，50s252ms（英文RealStartupRestoresTaskConfigurationAndMultipleSessions：Stored session did not restore超时）；84同产物最终精确FullyQualifiedName!~Live：56/0/0，44s956ms。Avalonia本轮同筛选556/0/0，1m23s。79同77产物55/1历史超时仍保留为偶发未修，83新超时亦未修，不能以84通过隐藏。计数来自实际输出，不称回读TRX Counters。

84最终双语LSP复制截图已AnalyzeImage，按钮和反馈完整可读，无明显缺字/覆盖/永久裁切；视口底部是滚动截取。非安装/沙盒成功或忙碌动画证明。沙盒采用现有共享VM外部替身测试+实际WPF绑定/事件检查，未做WPF控件注入；internal边界不扩，不用friend/反射/新抽象。真实安装、连接禁止执行。外部集成、高DPI/极端布局与读屏、保存故障注入、目录全部超时/取消分支均明确未验；非无限完成门槛。阶段5未发现缺失用户功能。阶段6仅规划真实任务菜单/搜索/历史存档，本轮未实施。以下旧状态全部历史。

## 第六切片进行中（未验收）

已回读四文档和实际参考；54/0、555/0是基线。沙盒注入构造/真实设置服务/接口实际internal，WPF测试没有friend，不扩可见性/架构；沿现有可达入口验证并明确边界。补WPF失焦/状态及LSP入口；安装不点击、不执行外部工具，复制真实剪贴板且恢复。先有价值专项再全量、最终双语AnalyzeImage，结果待登记，不进入阶段6。

## 第五有界切片最终：专项2/0，WPF54/0，Avalonia555/0

新增WpfModelCatalogTests.CatalogLoadingCancellationFailureAndRecoveryThroughRealInputAsync，双语真实输入打开生产设置、改端点/点发现；本地TcpListener驱动生产OpenAI客户端（不mock仓库实现）。断言请求路径、加载按钮禁用/进度/本地化状态、端点变更取消后的UI复位、401失败、200恢复及发现模型添加。未断言服务端观察到取消，不称所有取消/超时已验；无真实服务/个人密钥。生产仅目录XAML命名、Polite状态、列表换行/ToolTip；实际读屏和极长名称未专项。

72-model-catalog修正测试Dispose编译错误为既有确认关闭/DisposeAsync后发布成功；73-model-catalog-focused为2/0/0，3s994ms；同一72执行74-model-catalog-final-full，精确FullyQualifiedName!~Live为54/0/0，43s479ms。Avalonia同筛选本轮555/0/0，1m18s。计数来自沙盒控制台/Avalonia日志，不称已回读TRX Counters。最终代码后无改动，仅文档。74最终中英文加载/失败/恢复六图实际AnalyzeImage：无明显缺字/覆盖/自身裁切，恢复模型/添加可见；恢复状态视口外，仅测试断言，不冒称图证。详细GUID见摘要。

沙盒/LSP仅探索，WPF缺入口仍缺入口；不执行工具/安装/复制，不称已验依赖调用。剩余阶段5：沙盒失焦/状态、LSP安全安装/复制提示、真实模型鉴权/代理/指令加载、保存忙碌/故障/重复点击、目录超时/其他取消路径/服务端取消证据、读屏/高DPI/长内容、空值步进/逐项能力恢复、历史中文偶发点击。未扩聊天历史，未改命名空间/TFM/包/只读参考，不进入阶段6。

### 第五切片开始记录（历史）

已读四文档与真实Avalonia/共享VM；基线69专项2/0、WPF52/0、Avalonia555/0。选择模型目录加载、连接变更取消、失败与恢复的本地HTTP真实输入闭环；不直接Execute/赋业务VM，不mock仓库实现。沙盒真实依赖启动程序、LSP参考直接dotnet，无共享安装命令，本轮仅探索、不执行或补入口。专用发布/Windows沙盒专项通过后才双方精确FullyQualifiedName!~Live回归和最终双语AnalyzeImage。阶段5未完，不进入阶段6。

## 第四有界切片最终测试：69版本专项2/0，全量52/0/0

先同步四文档后实际跑65，66为0/2：模型集合更新不等于字段生成，旧SettingsSaved不等于本次保存完成。本轮WpfModelSettingsTests补字段生成及落盘首选值/非忙碌等待；WpfInput仅补坐标和命中控件诊断，不打印输入内容。不加固定延时、不Execute/赋VM替代输入。67的68专项1/2，中文改名点击一次未命中；69的70专项2/0及71全量52/0/0（41s311ms）均通过，69后未改代码；点击稳定性仍保留未证实根因的残余。Avalonia本轮精确FullyQualifiedName!~Live为555/0/0，1m19s。最终71双语四图已实际AnalyzeImage，无明显必须修复的缺字/裁切/覆盖；图片GUID见摘要。未测高DPI/长内容、在线连接、空值步进及逐项能力恢复，不宣称全部阶段5完成，不进入阶段6。

## 第四切片开始时交接快照（历史）

42—64多轮专项排查此前未同步文档，不能用旧50/0代表当前版本。当前65-model-services包含Providers.Count==2后读取第二服务的保护及滚动/开关状态等待修正，尚未执行。下一步先跑65真实输入专项定位点击失败；如裁切/遮挡则修真实布局或定位，不盲增延时，不以Execute/赋VM代替交互，不输出密钥。保持Avalonia数值范围和空值语义。专项成功后再跑WPF全量、Avalonia精确FullyQualifiedName!~Live并实际AnalyzeImage最终双语图；不进入阶段6。

## 第四有界切片原始范围（未验收）

从50/0基线继续：亲自核对Avalonia/共享VM，补首选模型、既有字段边界、多服务离线真实输入测试；GUID隔离，无个人配置/联网/密钥明文。先专项后全量，双语截图审阅；不扩TRX或资源所有权设施，不进入阶段6。


## 当前最终状态：阶段5第三切片离线配置有界通过，阶段5整体未完成

本轮仅收尾四文档与撤回无效测试副作用；亲自执行，无编程委派、无终端/脚本。生产代码、命名空间、版本、TFM及只读参考未改。下方第二切片及更早状态全部为历史。

- 第三切片交接：DeepSeek/指令专项2/0、35-key-focused双语截图已审；39-third-final-full全量50/0/0；Avalonia精确`FullyQualifiedName!~Live` 555/0、交接日志已回读，本轮未重跑。不得引用第二切片TRX作为第三切片证据。
- AssemblyInfo原新增AssemblyInitialize仅为相对报告路径调用SetCurrentDirectory，影响整个进程且39仍无回收TRX，已撤回；原DoNotParallelize/AssemblyCleanup保留。
- 撤回后仅一次验证发布`artifacts/phase5/40-cleanup-validation`构建成功、退出码0；Windows沙盒新全量`artifacts/phase5/41-cleanup-final-full`为50/0/0，28s581ms，含DeepSeek/指令双语测试。41为最终源码新验证，非沿用39。既有MSTEST0037警告留存。
- TRX回收失败不阻塞；最终计数来自沙盒控制台摘要，未读取TRX Counters。不新增报告设施、不为回收反复发布。控制台部分中文乱码，但数值与测试名称可识别。
- 图片结论仅归属已审35：39另有截图，但未获得35/39生产DLL可靠同一性证据，不能称35审图证明39/41视觉；41截图本轮未再审。详细GUID及边界见[阶段5摘要](../../../artifacts/phase5/acceptance-summary.md)。

`DeepSeekAndInstructionsPersistThroughRealInputAsync`中英文：独立GUID目录，真实输入；密钥默认掩码/显隐/隐藏清明文/清空，返回不落盘/重进草稿，保存与三次同目录Open恢复；指令开关/路径启用编辑、禁用保留路径、草稿与保存恢复。测试虽创建离线指令文件，但没有断言实际指令加载或会话效果；仅配置验收，缺文件/加载失败未验。Open不是重启OS。无联网、不读个人配置、不输出密钥明文。

下一切片仅定范围不实施：首选模型有效/空/失效及改名删除回退/保存恢复；ContextWindowSize和MaxOutputTokens可空整数文本框空/非法/负数/零/溢出及共享校验反馈，Provider/名称/API ID/能力开关；多服务离线增改删、隔离、草稿/保存恢复和首选归属，双语图及双方回归。不擅加数值范围/步进。LSP安装/更新/复制命令与真实在线发现/鉴权分别单列；真实指令加载、沙盒/代理连接、公共反馈/故障/重复点击、高DPI/长内容仍剩余，不进入阶段6。四文档同步后逐份回读。

## 历史最终状态：阶段5第二切片有界验收通过，阶段5整体未完成

本次仅证据及四文档收尾，未改生产/测试代码、项目配置、命名空间、版本、TFM或只读参考。未委派编程、未用终端/脚本或自行启动进程。不进入阶段6。

- 最终WPF：`artifacts/phase5/29-general-final-full`，48/0/0；`TestResults/Administrator_EN-DEV-01_2026-10-28_15_28_35.0522155.trx`第882行Counters total/executed/passed=48，failed/notExecuted=0，已回读。
- 最终Avalonia：本次首先回读最后日志1–32行，精确`FullyQualifiedName!~Live`，555/0/0，51s，退出码0。`Code/Test/PrismCodingAgent.AvaloniaShell.Tests/TestResults/lindexi_DESKTOP-51A5UGG_2026-10-28_23_29_25_net10.0.trx`第3405行Counters已回读。日志可用未重跑；计数不累加专项。以上路径相对PrismCodingAgent。
- Avalonia测试csproj的TRX设置仅`VSTestLogger=trx`，无额外依赖、目标或输出目录变动；已产生最终TRX，无需再改。既有TFM/LangVersion/版本保持不动。资产缓存I/O提示不影响生成，测试Watermark过时与MSTEST0037警告留存，不扩本轮修复。

### 第二切片测试实际覆盖

`LanguageProxyAndSandboxPersistThroughRealInputAsync`中英文展开，GUID数据目录、真实鼠标键盘、三次同目录Open。语言en/zh-Hans双向选择，保存前不应用、保存后生效、重进与再次Open恢复，最后恢复原语言。代理默认禁用、启用编辑地址/本地绕过、返回不落盘/重进保留草稿、保存恢复、禁用后保留值。沙盒开关/工具路径/地址离线保存恢复，禁用时不可编辑但值保留。落盘开关/语言及再次Open地址/路径/绕过断言通过；Open不是重启操作系统。

语言、代理、沙盒均为离线配置验收，未启动配置中的工具、未访问离线地址，不代表真实代理联网、模型鉴权或沙盒连接。Avalonia参考专项为真实输入/截图，不声称也验过同样的保存重启闭环。

### 图片与版本

25-general-focused到29仅测试滚动调整，无生产变化，25视觉证据仍适用当前生产版本，无需无意义重跑；最终功能以29 TRX为准。本次绝对路径AnalyzeImage复核八图均1440×900：主要文案/控件可读，无可确认永久裁切；视口边缘截断非永久缺失。皮肤、禁用对比度、间距差异保留；非像素一致。WPF关闭后保留离线值，而参考沙盒实际启用，代理含启用/禁用，不将状态和值差异判为串绑。静态图不证明持久化或连接；WPF有96DPI断言，不声称参考逐图DPI或高DPI覆盖。完整八图GUID及绝对路径读取边界见[阶段5摘要](../../../artifacts/phase5/acceptance-summary.md)。

### 阶段5剩余及下一切片

| 实际设置项 | WPF当前可用性 | 尚需处理/验证 |
|---|---|---|
| DeepSeek独立密钥 | 已有SecretInput和绑定，可编辑 | 本字段显隐/掩码/清空、草稿/保存/再次Open待专项，不做鉴权 |
| 指令文件开关/路径 | 当前WPF设置页无控件 | IsCopilotInstructionsEnabled、CopilotInstructionsPath最小接入及离线保存恢复；真实加载/异常未验 |
| LSP安装/更新、复制命令 | WPF无入口 | 参考两Click处理的外部安装、剪贴板未验，不猜其他选项 |
| 沙盒失焦连接与状态 | 离线配置可用，无参考事件/连接状态区 | 真实连接、进度及错误反馈未验 |
| PrimaryModel及模型边界 | 首选模型输入、手动模型编辑可用 | 首选模型自身恢复、数值范围/步进、多服务、在线发现/鉴权未完整验 |
| 公共设置反馈/代理路由 | 保存/返回/文字状态与代理配置可用 | 无参考IsBusy进度/保存禁用绑定；保存故障、重复点击、高DPI/长内容、真实路由未验 |

下一切片限定DeepSeek独立密钥离线闭环补验，以及指令文件开关/路径的最小WPF接入与离线保存恢复、双语截图及双方回归。本轮不实施；不启动LSP/外部进程，不验剪贴板或真实沙盒/代理/模型联网，不扩聊天/历史/归档。计划、矩阵、README、摘要已同步并回读，以下旧计数和待验收措辞均为历史。

## 历史：阶段5首切片有界验收通过；完整阶段5未完成

当前源码发布20-label-final，唯一新增代码是SettingsView.xaml复用DefaultModelHint增加可见首选模型标签。先验证16版后实际读图发现该缺字提示，再最小修复并重跑：21-label-focused模型+SecretInput双语言4/0/0（7s393ms）；22-label-final-full WPF46/0/0（16s448ms）。最终TRX TestResults/Administrator_EN-DEV-01_2026-10-28_15_10_09.6831909.trx，Counters已回读。Avalonia最终精确FullyQualifiedName!~Live 553/0/0（52s，退出码0），日志已回读，无本轮Avalonia TRX。未用TestCategory误筛，无失败重跑，无范围外聊天修改。

真实删除保存后第三次Open验证模型集合归零、无模型引导可见、落盘OpenAIConfigurationList空数组通过。AnalyzeImage实际审阅最终中英文16张配对图：设置顶部、模型顶部、底部锚点和无模型引导，1440×900，无明显永久裁切/缺字/串绑。WPF断言96DPI，Avalonia同环境布局记录96DPI，模型参考未逐张输出DPI，不声称高DPI覆盖。无模型WPF已重启、参考未重启，不混同配置值状态。

模型编辑/设置容器/无模型引导按同结构可读可用通过；不是像素一致或完整阶段5完成。按钮皮肤、数值微调、间距等留精修，未移植聊天背景不阻塞，其他设置待后续，不进入下一切片。完整TRX/图片GUID/边界见[阶段5摘要](../../../artifacts/phase5/acceptance-summary.md)。以下待验收和旧计数均为历史，不冒充当前结果。

## 本轮开始快照（已完成）：16版待验收

artifacts/phase5/16-fields-final 最后标签/卡片/截图锚点修改未验证；旧WPF46/0、Avalonia553/0不代表当前源码。待跑模型、SecretInput专项与最终WPF全量、Avalonia精确 FullyQualifiedName!~Live；待审阅最终中英文同内容/尺寸/96DPI/滚动锚点图片。保留真实删除保存再启动无模型验证。视觉仅验模型编辑/设置容器/无模型引导同结构可读可用；按钮皮肤、数值微调、间距后续精修，不以聊天背景阻塞；阶段5其他设置仍待做。

## 历史阶段5首切片：离线功能通过，视觉未通过

最终05-wpf发布成功；07模型专项中英文2/0/0（5s813ms），08已有SecretInput显隐专项2/0/0（1s156ms），09-final-full最终WPF46/0/0（14s620ms，TRX Counters已回读）。Avalonia真实参考专项2/0，最终默认Debug排除Live553/0/0（48s，退出码0，日志已回读）。06不支持的筛选参数未运行测试，已更正，不计通过。

密钥明文诊断已移除，相同值不重复设置Password已验证。真实输入完成添加/编辑/删除、校验、未保存返回、重进、保存返回和保存后重启恢复；删除后的再次启动未覆盖。AnalyzeImage审阅16张真实中英文关键图，确认可读/掩码，但设置布局、字段分栏和无模型引导与Avalonia存在明显差异，不能记视觉对齐通过或阶段5完成。仅同一首切片，其他设置待做。

截图GUID及实际边界见[阶段5摘要](../../../artifacts/phase5/acceptance-summary.md)。以下为已覆盖的交接状态。

交接`artifacts/phase5/04-focused`：模型专项双语言0/2，密钥真实输入回写超时。SecretInput相同值不重复设置Password尚未构建验证，当前不得称闭环通过。优先检查真实输入与绑定并移除明文诊断；随后回归显隐专项、添加/编辑/删除、校验、保存返回/重进/恢复。仅离线独立AppData，不访问个人配置。最终需双方真实同场景中英文图片审阅及WPF全量/Avalonia排除Live回归，其他设置页仍待做。

## 最终状态：阶段4完成

范围仅基础资源、必要组件和主窗口框架；模型配置/设置、任务历史归档、聊天输入输出为阶段5—8。以下历史“必须完成业务才能结束阶段4”说法作废。

- 本轮首先回读最后Avalonia日志：默认Debug、排除Live，553通过/0失败/0跳过，49s，退出码0。未重跑、非历史计数。
- 菜单最小补验直接复用RealInputAndRenderedSurfaces宿主，应用生产TaskMenu、TaskMenuItem、DangerTaskMenuItem；真实鼠标打开、背景/行高断言、独立HWND表面截图和Escape关闭。不实现阶段6业务。
- SecretInput专项使用32高控件与白色内容Grid，消除原宿主拉伸/透明截图的按钮不可辨认证据缺口；不改生产显隐实现、不添加生产测试API。
- 仅发布一次：`artifacts/phase4/23-final-acceptance`（Release/win-x64/framework-dependent）。专项`24-final-focused`为4/0/0、2s845ms；最终排除Live全量`25-final-full`为44/0/0、9s277ms。计数包含中英文展开，不将专项累加到全量。
- 最终TRX：`25-final-full/TestResults/Administrator_EN-DEV-01_2026-10-28_14_07_06.6200340.trx`，已回读Counters。此前19发布/22全量44/0/0属上版，仍保留，不混为最终证据。
- 授权AnalyzeImage对最终25全量12张目标图完成审阅：主窗双语言两尺寸基础框架可接受、无明显裁切；图片真实红色渲染；密码默认仅圆点、显示changed-key、眼睛按钮可见；菜单浅色圆角及正常黑/禁用灰/危险红项真实呈现。具体判断归属图片分析，不冒称助手目视。绑定/真实点击/再次隐藏明文清空由专项断言证明，非静态图片证明。
- 残余：禁用灰色对比偏低及按钮/间距精修；未验高DPI、长内容、原生装饰、在线服务。占位不是业务完成。

截图GUID索引、审阅边界及阶段5首切片见[phase4最终摘要](../../../artifacts/phase4/acceptance-summary.md)。本轮仅两个测试文件与四份文档变更；命名空间、包版本、TFM和只读参考不变，无编程委派、终端或脚本。


## 历史：首切片视觉基础/主框架通过（已覆盖）

本节覆盖下方上轮图片阻塞记录。授权的 AnalyzeImage 已分别实际审阅中英文双方1440x900与1280x720，初审及修复后复审各八图；不冒称助手亲自目视。

本轮仅改 MainWindow.xaml 根内容背景、搜索高度32与内边距、禁用底部导航图标；既有 RealStartupRendersShellAndTaskInputAsync 补白色内容背景与搜索高度断言，保留真实鼠标任务切换/搜索及尺寸断言。没有启用未实现入口，没有伪造模型业务。

发布 `artifacts/phase4/13-wpf-visual` 一次成功；`14-wpf-visual-focused` 使用不支持的filter-method参数，未运行，不计通过。更正为方法名筛选后 `15-wpf-visual-focused` 双语言 **2通过/0失败/0跳过，3s196ms**，TRX与最终截图均保留。未重复整轮；下方WPF34/0和Avalonia553/0属于上版证据，不宣称修改后全量。

最终图像分析：侧栏白底文字可读，任务浅灰选中底与导航图标可见，搜索高度接近，两尺寸当前可见中英文无明显裁切。中文评基础视觉可接受，英文评基础视觉接近；首切片按视觉基础/主框架范围验收通过，保留按钮蓝色字重、搜索描边间距、任务状态图形、底部/页脚尺寸及阴影精修项。模型占位、禁用导航/保存不算业务对齐。模型、聊天、归档、历史、设置和任务菜单状态属于阶段5—8，再验真实业务内容，不是阶段4门槛。

最终路径、专用分析结论与边界：仓库根 `artifacts/phase4/acceptance-summary.md`。不覆盖原生装饰、125%/150%DPI、长文本或列表极限。

## 上轮记录：阶段4首切片进行中（已覆盖）

最终WPF Release win-x64：单方法双语言 **2/0/0，2s094ms**；同版排除Live全量 **34/0/0，8s771ms**。发布10-wpf-final，专项11-wpf-focused，全量12-wpf-final-full（相对PrismCodingAgent/artifacts/phase4），TRX及ShellScreenshots均保留。Avalonia撤回持久Exe配置后默认Debug排除Live **553/0/0，50s，退出码0**。

任务创建Insert(0)让原首按钮成为当前新任务，旧定位点击了错误目标；按原任务ID选Button后真实SendInput切换断言通过，无Execute绕过或删断言。小尺寸截图前移至创建前，确保双方同一任务状态；补1280x720、96DPI、清空搜索恢复断言及原生尺寸输出。1440x900内容对应1456x939WPF外窗，差16x39；双方内容截图不含Windows原生装饰。

最终中文WPF/Avalonia四图已亲自调用读取，但返回PNG数据URI而非可目视审阅图像，**实际读图比较未完成**，英文亦未阅读。无模型容器/未实现提示及禁用设置保存不算完整对齐；自动测试通过不等于首切片验收通过，阶段4保持进行中。[详细记录与最终路径](../../../artifacts/phase4/acceptance-summary.md)（以PrismCodingAgent根下artifacts实际路径为准）。下段交接状态为过程记录，已被本节覆盖。

仅主窗口视觉资源与基础布局。交接WPF布局首次0通过/2失败，真实鼠标切换任务超时；按任务ID选择按钮后未重验。Avalonia布局专项交接2/0。先单项真实输入定位修复，再双语言专项和最终全量；不Execute替代鼠标、不删除断言。最终截图需同语言/内容尺寸/DPI亲自读取比较；无模型容器及未实现功能不计完整对齐。当前不得记首切片通过。下方阶段3是历史证据。


## 阶段3最终状态：完成（用户批准范围纠正）

本节覆盖以下所有历史待开始/失败/阻塞描述。最终 Release win-x64 发布 `artifacts/phase3/32-scope-corrected`；Windows沙盒排除Live整轮 **32通过、0失败、0跳过，8s426ms**，结果 `artifacts/phase3/33-scope-corrected-wpf`（路径相对仓库根 PrismCodingAgent）。Avalonia最终默认Debug排除Live **551/0/0，1m21s，退出码0**。

删除 PartialStartupFailureReleasesOwnedResources 一个固定Assert.Fail方法，减少双语言两项无实际释放验证的失败；没有Ignore。保留正常启动、任务配置/多会话ID/正文恢复、真实失败显示、取消退出继续运行、确认退出停止任务、重复Dispose完成、共享宿主正常结束。参数专项及两种真实启动所有权入口继续保留；最终Application.Run两模式补验位于35-owned-final、36-external-final，均exitCode=0。

用户明确批准不重构资源所有权、不搭建内部逐对象释放测试；逐对象释放/恰好一次/并发Dispose/清理再次抛错均未证明，不再阻塞阶段3。不把失败窗口或宿主退出称为所有资源释放证明；没有已复现泄漏、死锁或原异常丢失的结论。Runtime保留停止等待、顺序释放及共用任务，撤去嵌套finally；Factory撤去宽泛失败清理包装。最终回归支持保留用户可见正常行为，非所有异常路径保证。

最终证据及限制见 `artifacts/phase3/33-scope-corrected-wpf/acceptance-summary.md`。本轮无委派、终端或脚本，未改包/命名空间/Cvte.Paint.Engine；阶段4未开始，下一切片为主窗口视觉资源和布局。

## 历史：最新定点结果（已被上节覆盖）

阶段3未完成，阶段4未开始。本轮亲自编码、验证，无委派/终端/脚本。最终Release win-x64发布29-final-recovery成功；31-final-wpf整轮排除Live：32通过、2失败、0跳过，7s287ms。Avalonia排除Live默认Debug：551通过、0失败、0跳过，退出码0，1m20s。

WpfStartupRecoveryTests的恢复专项先单跑28-sessions-focused为2/0，再执行清理专项30-cleanup-focused为0/2。恢复验证使用具体两任务及三会话ID、正文、归属和当前会话规则：历史目录共享，每任务另有自己的空白当前会话与预设欢迎信息；打开历史后内存归属更新为当前任务。不是把期望数从2改为4。

清理专项删除全部私有反射和FirstChance订阅。缺目录失败发生时没有已启动的请求/工作区缓存/后台运行，公开启动入口不提供已创建运行时引用，尚未找到合规的真实资源释放观察方案；保留显式Assert.Fail，不忽略、不跳过，不把失败窗口当释放证明。Runtime/Factory的finally会尝试后续资源释放，但清理异常覆盖原异常、前置同步解绑抛错阻断后续释放仍是未验证风险。本轮未改生产。

最终中英文恢复截图已亲自读取，宿主退出窗口0、Dispatcher完成、线程停止。准确路径、完整结果、审查边界及剩余事项见仓库根下artifacts/phase3/31-final-wpf/acceptance-summary.md。后续须补真实部分失败释放证据并重跑全量，当前不得标记阶段3完成。


## 最新实际进度：阶段3宿主修复切片

阶段2已实际恢复18通过、0失败、0跳过；阶段3进行中，不是待开始或全部完成。后文早期“不修改实现”“当前专项未通过”等属于历史，不代表最新状态。

- 直接创建真实生产App(ownsStartup:false)，不派生测试Application；准确生产组件URI加载App.xaml BAML。App显式区分生产自动启动所有权，基础设施不自动打开个人数据。
- App.xaml真实资源Brush值、原有资源流长度、窗口资源解析断言均保留；旧模板StartupUri断言替换为真实生产资源断言。
- 修复MainWindow只读ActiveWorkTask的TwoWay绑定；真实输入前等待布局，避免恢复窗口退出确认按钮坐标尚未就绪。清理错误单列失败，不覆盖原始测试异常。
- 最终Release win-x64发布`artifacts/phase3/12-layout-fix`退出码0；WpfStartupTests.cs:44一项MSTEST0037。最终同版运行`artifacts/phase3/13-wpf-run`：24通过、0失败、0跳过，4s257ms（阶段2的18项+启动测试双语言6项）。沙盒未单列数值退出码。所有业务数据使用沙盒StartupData/GUID，未用个人目录。
- 双语言任务ID恢复、取消按钮/Enter/Escape/确认退出、再次Dispose通过；真实配置损坏失败窗口通过。dispatcher-shutdown：Windows=0、HasShutdownFinished=True、ThreadAlive=False。
- 本轮亲自加载中文真实启动、退出确认和失败窗口3张图；准确GUID及文件路径见`artifacts/phase3/13-wpf-run/acceptance-summary.md`（相对仓库根）。英文图已生成但未逐图审阅。截图不是完整业务页对齐证明。
- Avalonia离线排除Live：543通过、0失败、0跳过，退出码0，1m19s；既有MSTEST0037。
- 待补：参数兼容（含data-directory与debug-onboarding）、真实OnStartup入口、任务消息历史恢复、部分初始化失败资源释放、运行中取消确认及释放、公开App(bool)所有权专项测试。不开始阶段4。

本轮亲自执行，无委派/终端/脚本；未改包、命名空间、Cvte.Paint.Engine。

## 当前范围

**阶段 2 已完成：显式 UI 主体投递契约下的基础设施专项验证 18 通过、0 失败、0 跳过。阶段 3 待开始。** 本项目使用 net10.0-windows、WPF、MSTest 4.0.2，引用 WPF Shell，不引用 Avalonia Shell。WpfInfrastructureTests 当前为7个测试方法、参数展开9项、双语言18结果。未移植业务界面，下方业务截图清单仍全部待实现/待验收。

## 最终契约与证据（本次收尾）

- 用户已批准：保留单一生产 WPF Application / 共享 STA Dispatcher。MSTest 正常管理实例、参数与生命周期；真正 async 的初始化、测试、清理将完整 UI 主体显式通过 RunUiAsync / OnUiAsync 投递并 await，在主体内保留线程、STA、DispatcherSynchronizationContext、Dispatcher.CheckAccess 和 await 后断言。**不保证 MSTest 原始生命周期入口及其内部 ConfigureAwait(false) continuation 全在 UI**，不靠升到4.1.0或外层包装作此保证。
- 最终 Release / win-x64 / framework-dependent 发布为 `artifacts/phase2/21-final/`（路径相对 PrismCodingAgent 根目录），已回读既有发布日志：退出码0。本轮不构建、不重新发布、不修改实现/功能/包/命名空间或只读 Cvte.Paint.Engine，不委派，只亲自核验证据并更新三份文档。
- csproj 与最终 deps.json 均确认 MSTest **4.0.2**、Microsoft.CodeCoverage **18.3.0**。后者保留用于已发布 MSTest 覆盖率扩展的部署依赖，不是业务功能或本轮新增：发布含 Core/Instrumentation/Interprocess、原生引擎及 props/targets；Microsoft.CodeCoverage.targets 的 CopyTraceDataCollectorArtifacts 明确用于发布时复制收集器依赖。18-no-coverage-run 的 deps.json 无直接引用但仍有覆盖率扩展和相关DLL，不能仅凭目录名推断依赖不存在。本轮缺其原始失败输出，不虚构异常或声称所有MSTest项目都必需此包；直接依据限于当前固定发布及成功运行，未采集/验收覆盖率报告。
- 最终运行证据 `artifacts/phase2/21-final-run/`：lifecycle-evidence.txt 18条均 phase=3、thread=15、STA=STA、context=DispatcherSynchronizationContext、windows=0；结合源码真实 async 初始化/测试/清理断言验证，摘要本身不代替各原始入口的逐点线程日志。
- cancellation-evidence.txt 四条覆盖中英文、普通异步工作和输入等待：requested=True、stopped=True、hostReusable=True。dispatcher-shutdown.txt：Windows=0、HasShutdownFinished=True、ThreadAlive=False、CleanupThread=4、UiThread=15。支持协作取消停止后复用与非UI线程清理，不保证强制中止不协作代码。
- 本轮亲自读取中文三张 PNG：`21-final-run/ShellScreenshots/RealInputAndRenderedSurfaces/zh-Hans/d50aa4382c2b4f77acba044aa2109094/` 内01-typed-content.png（输入内容）、02-popup-surface.png（独立Popup）、03-menu-surface.png（菜单项），均非空。英文对应 `en/e5e0a9babc674c758ba636dc9945f658/` 三张此前已读。它们仅是基础设施测试表面，不是生产业务页面，不证明业务语言、视觉或功能已对齐。
- 21-final-run 未发现可读TRX。本轮使用专用Windows沙盒入口重跑同一21-final测试程序，使用程序参数 `--report-trx`、`--results-directory TestResults`、`--report-trx-filename phase2-final.trx`；返回产物位于 `artifacts/phase2/22-report-recovery/`。控制台 MSTest4.0.2 / .NET10.0.1 / win-x64 汇总为**总计18、成功18、失败0、跳过0，2s 604ms**。程序仍把相对报告目录解析至任务外 `C:\lindexi\WinRemoteShell\TestResults\phase2-final.trx`，回收目录未含TRX；不声称完成逐项TRX核对。沙盒返回未单列数值退出码，不伪称独立退出码记录。此次shutdown证据同样窗口0、关闭完成、线程已停止（清理线程16/UI线程15）。报告回收限制不拖延文档，不作为业务验收证据。

本轮仅重跑已发布基础设施程序，不运行业务或在线测试。阶段2按批准契约已验收，阶段3尚未开始。

## 历史诊断（非当前状态）

以下至“截图支持”前为早期14项失败时的诊断与建议；其中“本轮”“当前”“待批准”“未验证”均指历史轮次，已被以上最终结论取代。

监督者提供的历史结果：两轮修复未解决共享 STA 异步生命周期问题，完整 14 个结果均失败；4.1.0 试升后已回退。本轮亲自检查源码及 `artifacts/phase2/08-complete-fixture/`，其 deps.json 确认为 MSTest.TestAdapter/TestFramework 4.0.2。归档有部署产物和 TestResults 目录，但部署 Out 为空，未见可读失败文本/TRX 或 ShellScreenshots；因此 14 失败是监督者提供的历史结论，不是本轮独立重跑或逐项栈复核。最近保留构建日志为退出码 0、1 个 MSTEST0037（WpfInfrastructureTests.cs:106）、0 错误，不是执行通过证据。

本轮仅更新计划、验收矩阵和本 README；未修改实现/包版本，未运行构建、基础设施/业务/在线测试或程序，未委派子智能体。

## 运行环境

- 在 Windows 上运行，需要可用的交互桌面；WPF 没有使用 Avalonia.Headless。
- `[WpfTestClass]` 当前只将语言循环与 MSTest `inner.ExecuteAsync` 的入口投递到共享 STA。**不保证 MSTest 完整异步生命周期都在该线程**；框架内部 ConfigureAwait(false) 后的调用可能离开 UI，当前专项测试未通过。
- WpfTestSession 创建生产 WPF App、调用 InitializeComponent、取消 Navigating，设置 OnExplicitShutdown 并运行 Dispatcher.Run；已不是自建空 Application，但不初始化业务运行时，不代表生产启动已验证。
- 禁止并行、按 Lang.SupportedLanguageTags 执行中文和英文、参数显示名、窗口/语言/Culture 恢复均有代码，尚无成功专项验收证据。
- AssemblyCleanup 有从非 UI 线程请求 Application/Dispatcher 关闭并 Join 的中间实现；无死锁、无残留窗口和失败路径退出尚未验证。ExecuteAsync 的 20 秒 WaitAsync 不取消底层任务，不能称超时后工作已停止。

## 阻塞诊断与修复建议（未实施）

Avalonia 的实际组合不是“外层 Dispatch 自动保证所有生命周期”：仓库 AvaloniaTestLifecycleTests 的初始化为同步方法，异步清理主体显式 Dispatcher.UIThread.InvokeAsync；测试方法 await 则使用 UI 上下文。HeadlessUnitTestSession 提供队列、应用同步上下文与 DispatcherFrame 消息泵；AvaloniaTestClassAttribute 尾部 TaskScheduler.Default continuation 用于避免在 Headless 线程内清理并等待自身，不是修复 MSTest 内部线程漂移。不能用其历史 543 个离线通过结果证明 WPF 当前更强的异步生命周期契约成立。公开 Headless master 源码仅作机制参考，本轮未取得精确 12.1.0 标签源码，不声称已审计对应二进制内部实现。

最小必要设计是**单一 WPF Application/Dispatcher 所有者 + 活跃消息泵 + 每段 UI 操作明确回到该 Dispatcher**，而不是再给 inner.ExecuteAsync 入口增加未经证实的调度包装。

优先候选：保持 4.0.2 和共享 WPF 宿主，保留真正 async 的初始化/清理，将各自完整 UI 主体显式投递并 await；UI/线程/上下文断言仍应在实际 UI 主体执行，测试使用同一入口，MSTest 仍正常管理实例、参数及生命周期，不反射手工调用、不跳过或删断言。**这改变了“原始生命周期入口全在共享 UI”的契约，必须先由用户批准；本轮不移动任何断言、不应用该方案。**

[MSTest 公开执行控制](https://learn.microsoft.com/dotnet/core/testing/unit-testing-mstest-writing-tests-controlling-execution)支持 Windows 上 STATestClass/STATestMethod（3.6+）；4.1 起 `STATestMethod(UseSTASynchronizationContext = true)` 可保留异步 STA continuation，默认 false。但它不是共享 WPF DispatcherSynchronizationContext、现有 Application 所属线程或完整生命周期的保证；UITestMethod 的官方用途是 UWP/WinUI。单纯升级 4.1.0 不能作为修复结论。参见 [testfx #5729](https://github.com/microsoft/testfx/issues/5729)。

若必须坚持“原始生命周期入口与 continuation 全在同一共享 WPF STA”，须先核验框架正式的整个生命周期/宿主集成支持，再决定框架版本/运行器和 Application 所有权。**用户需选择显式 UI 边界方案，或坚持强契约并选择受支持集成；任何版本、包范围或跨用例线程共享架构调整均不自动决定。**

解阻门槛：补原始失败日志，锁定设计后先验证一个含真实 await 的异步初始化→测试→异步清理闭环，记录每个边界的线程 ID、STA、SynchronizationContext、Dispatcher.CheckAccess 与顺序；再验证完整 14 项、双语言/参数、异常恢复、资源、真实输入、PNG 和退出/超时。阶段 2 通过前不开始阶段 3。详见[对齐计划](../../../Docs/WPF与Avalonia功能界面对齐计划.md)与[验收矩阵](../../../Docs/WPF与Avalonia功能界面验收矩阵.md)。

## 截图支持

`WpfScreenshotSession` 接收真实 Window 和 TestContext；用例负责在 UI 线程创建并显示窗口、初始化真实运行时，并使用 AppDataDirectory 隔离数据。

当前代码的 `CaptureAsync` 渲染 Window.Content；`CaptureSurfaceAsync` 可显式接收 Popup.Child 或 ContextMenu。它等待 ApplicationIdle、更新布局，使用 RenderTargetBitmap 按实际 DPI 渲染，并以 PngBitmapEncoder 保存 PNG。这些能力已在最终18项专项验证及实际PNG中核验，但仅限测试表面，不代表业务截图完成。不会自动捕获/合成所有 HWND，也不包含原生标题栏、Mica、系统菜单或原生选择器。

输出目录：`ShellScreenshots/<测试方法名>/<语言>/<GUID>/`。图片按步骤编号，注册为 TestContext 附件；AppData 和图片均保留，不自动删除。截图用于人工查看，不是像素基线测试。

截图会话本身不注入输入；已另有 WpfInput 的 SendInput 鼠标、Unicode 键盘、激活/坐标与截止时间等待代码。RealInputAndRenderedSurfaces 用可观察测试控件验证输入、Popup/菜单及 PNG，不是业务场景；最终fixture已通过，真实输入和三类测试表面截图已验证；业务界面仍未覆盖。不得用直接调用命令或修改业务 ViewModel 冒充用户输入。

构建：`dotnet build Code/Test/PrismCodingAgent.WpfShell.Tests/PrismCodingAgent.WpfShell.Tests.csproj`

后续获准验证时的专项入口：`dotnet test Code/Test/PrismCodingAgent.WpfShell.Tests/PrismCodingAgent.WpfShell.Tests.csproj`。以上为后续运行参考，本轮没有运行这两条命令，仅通过专用沙盒入口重跑同一已发布程序回收证据；业务/在线测试不在本轮范围。

## 待实现截图用例清单

清单来自 Avalonia Shell 测试 README、ShellScreenshotSession 和现有截图测试；目前均未在 WPF 实现。

| Avalonia 参考类 | 后续 WPF 场景 |
|---|---|
| ShellScreenshotTests | 主窗口、无模型引导、通过鼠标进入设置 |
| ShellWorkTaskScreenshotTests | 创建任务、切换任务、搜索命中、无匹配、清空恢复 |
| ShellModelSettingsScreenshotTests | 编辑服务连接、手动添加模型、编辑显示名、保存、删除模型、恢复无模型状态 |
| ShellExitConfirmationScreenshotTests | 系统关闭入口、鼠标取消、Escape 取消、确认退出 |
| ShellHistoryScreenshotTests | 启动会话列表、搜索无匹配、清空恢复、任务历史、存档空状态、返回聊天 |
| ShellArchiveScreenshotTests | 菜单归档、存档列表、搜索命中与无匹配、清空、恢复任务 |
| ShellLanguageScreenshotTests | 切换另一语言、保存、主界面往返、切回初始语言 |
| ShellOptionsScreenshotTests | 代理默认禁用、启用与编辑、保存、重进保留、恢复默认 |
| ShellComposerScreenshotTests | 配置离线模型、多行草稿、本地选项切换、设置往返保留 |
| ShellTaskMenuScreenshotTests | 菜单重命名、保存、置顶、列表顺序 |

## 后续用例约定

- 使用真实 WPF 界面、运行时与服务，不用空白模板截图代表业务界面覆盖。
- 用户操作通过实际输入完成，关键步骤截图，断言导航状态和持久化结果。
- 每个用例独立数据目录，不读取个人生产配置，不发起在线模型请求。
- 等待完成信号或带截止时间的状态变化，不用固定休眠判断完成。
- 模型发现、在线聊天、工具输出、图片原生选择器、沙盒连接和保存故障不属于上述截图清单的已有覆盖。
- Responses 在线压缩测试不纳入本次基础设施验证。
