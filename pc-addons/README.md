# PC 汉化增补包

仅适用 Windows PC，依赖基础汉化和 BepInEx IL2CPP。关闭游戏并先备份 BepInEx。解压 Momusu-PC-Addons.zip，将其中的 BepInEx 合并到游戏根目录，不要套两层 BepInEx。不要复制源码文件夹到游戏中。回退时关掉游戏，撤下增补包新增的插件并恢复备份。

- MomusuUiZh 1.1.2：底部导航、关卡和商店入口、主页按钮、出击、筛选、皮肤名称、兽神技能等。不是所有游戏图片都已翻译。
- VoiceBox 1.0.4：图鉴语音中文字幕，17,922 条记录，主页风格对话框，使用微软雅黑 Light。多版本台词可能合并显示。
- BattleHintLines 1.0.0：战斗提示拆行匹配，附撤退费用和提示译文。含月度及联动签到修复。
- 主插件字体自动更新开关仅更新源码，增补包不覆盖主插件、配置和字体。

## 开发

使用 .NET 6 SDK，在 ui111、voice104、hint-lines 目录分别运行 dotnet build -c Release -p:GameRoot="你的游戏根目录"。游戏须已运行过以生成 interop。Images 与 MomusuUiZh.dll 放在同一目录下；另外两个 DLL 放入 BepInEx/plugins。源码中的 TSV 是编译用词表。

安装包 SHA-256：858F203DCA647237AF28BBC4DA6D62A206F66BC928C554077A5680C76C3C2DC6

新增 Mms60 1.1.0：独立 60 帧插件，附 TXT 说明。
