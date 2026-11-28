# 接入与验收记录

2026-11-27，当前 EXE 为 `gamestart.exe`，逻辑进程组：主进程、唯一 renderer、GPU、网络及音频辅助。选中组内成员后按路径、祖先关系、启动时间和包内 `app.guajifumo` 身份归一到主进程；renderer 状态通过原窗口访问。

已分析构建：EXE SHA-256 `CEDCCA78917636EB76357DB11CB83DB96089D7C09C7B53E8E7A22378F9C41F36`，ASAR SHA-256 `207578F92E03B29C46161F0C8181818890E1A69D877689A32FF2998103A5BF4D`。这些是证据和候选信息，不是未知版本拒绝开关。

`SyntaxContract` 从包表读取代码，不执行游戏包。在源码中唯一解析克隆更新、状态根、getter、通知、归一化、debounce、同步保存、存储访问、loader、物品/角色定义、物资汇总与扣除关系。操作时再次校验主进程实例与加载路径，并比对 renderer 的实际脚本全文摘要与本次结构解析的来源。混淆名随解析生成，不保存地址或 PID。

接入复用已验证的运行时公布回调机制：先核验 `node-debug-handler-<pid>` 映射和映像页；只在已证实属于本游戏的主进程调用。回环端口、监听者、唯一 Node 目标与 URI 全部校验，跨进程文件租约串行化。借用接口不关闭，自行启用的接口请求结束后关闭。接入/清理不确定状态保留，不自动重试。

renderer 的 getter 上临时设置条件断点，只捕获模块闭包引用并返回 false，不暂停游戏。捕获后立即移除断点；通过 Electron 官方 `webContents.debugger` 传输执行固定、字段白名单的请求，最终删除临时引用并释放调试连接。不修改 ASAR、写进程内存或留下持续业务钩子。

写入先运行实际 loader 校验候选及关联字段，备份存档，再在 renderer 线程调用克隆更新、检查完整差异集合、同步保存和完整保存回读。物资降低使用原扣除顺序；增加只添加差额。单项操作没有总量归并背包记录。保存失败或未知结果留下写入屏障；明确未执行的拒绝不留下该屏障。主程序所有页面通过 API 8 队列和后台快照协调，字段禁用锁定。

回归包括缺失/变化指纹、getter 改名、独立定义变化、错误/过期进程、重复更新器、保存调用变化、完整物资扣除语义变化。支持诊断本身不激活接口、不调用 renderer 或保存。

官方接口依据：[Electron Debugger](https://www.electronjs.org/docs/latest/api/debugger)、[CDP Debugger](https://chromedevtools.github.io/devtools-protocol/tot/Debugger/)。实机及模拟证据见上级 README；模拟和离屏渲染不代替原游戏游玩验收。
