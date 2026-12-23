梦痕档案 (Dreamtrace) — 团灭倒计时音效自定义指南 / Custom Audio Guide
====================================================================

[中文说明]
本目录存放模组内置的默认团灭倒计时音乐与音效（全部为 CC0 公共领域素材，详见 CREDITS.txt）。

■ 支持的 7 个标准音效名称（不含扩展名）：
  1. countdown-bgm  — 团灭倒计时背景音乐（循环播放）
  2. tick-normal    — 常规每秒倒计时滴答声（第 10 ~ 4 秒）
  3. tick-urgent    — 最后 3 秒紧急倒计时警示音（第 3 ~ 1 秒）
  4. vote-continue  — 玩家点击“重开本图 / 投币继续”时的确认提示音
  5. vote-giveup    — 玩家点击“放弃重开”时的提示音
  6. vote-pass      — 投票通过、即将回档重开时的成功提示音
  7. vote-fail      — 倒计时归零或投票未通过时的失败提示音

■ 如何永久替换为你自己的音乐/音效（更新模组不会被覆盖）：
  1. 不要直接修改模组目录里的文件，因为 Steam 创意工坊更新时会被还原。
  2. 请将你的自定义音频文件（支持 .ogg / .wav / .mp3 格式）放入：
       <游戏根目录>\QuickSave\Dreamtrace\audio\
     （可通过模组设置或存档根目录找到 QuickSave\Dreamtrace\，若无 audio 文件夹请自行新建。）
  3. 将自定义音频命名为上面对应的名称即可，例如：
       QuickSave\Dreamtrace\audio\countdown-bgm.mp3
       QuickSave\Dreamtrace\audio\vote-continue.wav
  4. 读取优先级：
     - 目录优先级：用户目录 QuickSave\Dreamtrace\audio\  >  模组内置 audio\
     - 格式优先级（同名时）：.ogg  >  .wav  >  .mp3
  5. 只需替换你想改的单个或多个文件，其余未替换的音效仍会自动使用默认音频。

--------------------------------------------------------------------

[English]
This folder contains the bundled default wipe-countdown music and SFX
for Dreamtrace (all CC0 Public Domain; see CREDITS.txt).

■ Supported 7 Standardized Cue Basenames (without extension):
  1. countdown-bgm  — Looping dramatic background music during wipe countdown
  2. tick-normal    — Per-second countdown tick (seconds 10..4)
  3. tick-urgent    — Urgent final-3-seconds countdown pulse (seconds 3..1)
  4. vote-continue  — Confirmation chime when a player votes Retry / Continue
  5. vote-giveup    — Muted decline cue when a player votes Give Up
  6. vote-pass      — Confirmation sting when the retry vote passes
  7. vote-fail      — Descending fail cue when the countdown expires

■ How to Permanently Override Any Sound (Safe Across Workshop Updates):
  1. Do NOT edit files inside the mod installation folder directly, as Steam
     Workshop updates will overwrite them.
  2. Instead, drop your own .ogg, .wav, or .mp3 files into:
       <GameDir>\QuickSave\Dreamtrace\audio\
     (Create the "audio" subfolder under QuickSave\Dreamtrace\ if it does not exist.)
  3. Name your file using any of the 7 basenames above, for example:
       QuickSave\Dreamtrace\audio\countdown-bgm.mp3
       QuickSave\Dreamtrace\audio\vote-continue.wav
  4. Resolution priority:
     - Folder priority:  QuickSave\Dreamtrace\audio\  >  bundled mod audio\
     - Format priority:  .ogg  >  .wav  >  .mp3
  5. You can override just one cue or all seven; any omitted cue automatically
     falls back to the bundled default.
