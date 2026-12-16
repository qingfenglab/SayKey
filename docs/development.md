# 语键开发与测试

清风实验室于 2026-12-16 整理了独立版本，变更了应用标识、蓝牙服务标识、数据与签名目录和使用说明。两端请配套使用。

[返回使用指南](../README.md)

## 连接和音频

正常版本的 Android 清单声明蓝牙、麦克风和振动权限，不使用网络。先通过系统配对，应用只列出已绑定且支持经典蓝牙的设备。Windows 监听自定义服务，要求链路认证和加密。首次使用还需输入 6 位连接码。Windows 在当前用户的 LocalAppData/SayKey 下保存最近授权设备地址的摘要，安卓在应用私有设置中保存上次电脑的地址，用于重连。忘记手机后会更新连接码。APK 没有后台录音服务。

手机在前台按住 100 ms 以上才启动单声道 PCM16、16 kHz 录音，每帧 20 ms。桌面端把它转换为 48 kHz 双声道，用共享模式 WASAPI 定向输出至 CABLE Input，绝不回退到扬声器。程序没有录音文件或云端识别。微信输入法或其他接收应用的处理方式由其自身决定。

协议版本 QYM1。验证成功后，手机端可发送保活、开始、结束和固定 640 字节的音频帧。两端单次上限为 15000 帧或 5 分钟，手机在最后 30 秒倒计时并尝试短振一次。电脑另有 5 秒传输余量。收音结束、超时或断链时，电脑端会清理语音快捷键。提供两个固定操作，`V` 表示粘贴，`J` 表示回车。两端都要升级才可使用。电脑仅在已授权、开关打开且没有收音时处理这两个操作，协议不接收任意键码或文本。同一键连续快速点按时会过滤 400 毫秒内的重复点击。手机不会在断开后自动重发按键。在收音收尾时仅暂存一次主动粘贴请求，最多等待 1.2 秒再发送。电脑端只检查剪贴板是否忙、格式数量和更新序号，不读取内容。等待期间切换窗口、撤销授权或超过 650 毫秒会取消粘贴。

## 从源代码构建

在 64 位 Windows 上，用 PowerShell 7、JDK 17、Android SDK Platform 36 和 Build Tools 36.1.0 执行。电脑端使用 Windows 自带 .NET Framework 编译器。若已有环境变量 ANDROID_HOME 和 JAVA_HOME，可省略路径参数。

~~~powershell
./build.ps1 -Sdk 'D:\Android\Sdk' -Jdk 'D:\Java\jdk-17'
~~~

产物在 out。完整构建会校验手机包签名，再把同一份 APK 嵌入 Windows 程序。仅构建 Windows 端可加 -DesktopOnly，这时向导提供手机端下载链接。首次构建的 Android 签名密钥和受 Windows DPAPI 保护的口令放在本机用户的 LocalAppData/SayKey/signing 下，未打进源码包。后续覆盖安装应保留原密钥。不同电脑生成的签名默认不相同。

## 检查

- 完整构建会运行 tests/SetupCheck.cs，检查声卡端口名称和内嵌 APK 的 SHA-256。执行 `build\SetupCheck.exe --preview` 可检查安装向导在四种缩放比例下的布局。向导只读检查启用的音频设备，不更改系统默认麦克风。驱动和输入法由用户从官网单独下载安装。

- 构建时执行 tests/ProtocolCheck.cs，覆盖认证、收音、帧、断开、繁忙、错误顺序、按键映射、重复点击和部分按键发送失败后的释放。测试使用模拟键盘。
- 先点「退出接收」完全退出，再启动 build/RadioCheck.exe，检查本机蓝牙服务发布和清理。tests/WindowCheck.cs 在有蓝牙适配器的 Windows 电脑上检查关窗、托盘还原、最小化、重复打开与两种主动退出方式。
- 在装有 sounddevice 和 numpy 的 Python 环境下运行 tests/loopback.py。用 730 Hz 合成音检查 VB-CABLE 回环，不触发真实键盘快捷键。
- tests/EmulatorBuild.ps1 仅在 build/emulator 下构造测试专用的另一包名。测试版通过 adb reverse 和 tests/TransportCheck.cs 在本机替代蓝牙传输，配对码固定为 123456。测试版不分发，不要把该测试用的安装包复制到手机。
- 发布前请用同版本的安装包和接收端验证蓝牙配对、前后台切换、松手结束、断线与重连。

## 许可与参考

Copyright © 2026 清风。语键采用 [GNU GPL v3.0](../LICENSE)（SPDX 标识 `GPL-3.0-only`）。VB-CABLE 和输入法由各自作者提供，未随语键分发。

[Android 蓝牙连接接口](https://developer.android.com/develop/connectivity/bluetooth/connect-bluetooth-devices) · [Windows 蓝牙 Winsock 服务](https://learn.microsoft.com/en-us/windows/win32/bluetooth/bluetooth-and-wsasetservice)
