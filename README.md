# Desktop Pets

A crow, a dog, a cat, and a mouse share your Windows desktop. They chase each other, bring you pictures, and find places to nap. They can chat with pixel text and their own little voices. Everyday behavior and casual chat work offline.

**[Download the Windows ZIP](https://github.com/KalenUNA/desktop-pets/raw/refs/heads/main/Desktop%20Pets.zip)**

1. Choose **Extract All**, open the extracted folder, and double-click `desktop pets.exe`.
2. Click the crow icon in the Windows system tray to open the controls. If it’s hidden, click the arrow next to the clock.
3. Click a pet’s portrait to show it. Click again to hide it.

### Optional Gemini dialogue

- Open **Settings → Pet chat** to preview dialogue, adjust its frequency, or mute the voices.
- To use Gemini, choose **Add Gemini API key** and enter your own [Google AI Studio key](https://aistudio.google.com/apikey). You can replace or remove the saved key in the same place.
- Choose **Generate Gemini dialogue from images**, select up to five images, and optionally describe what you did. Gemini 4 Hydrogen uses the selected images and your description to write dialogue.
- The app sends those inputs when you click **Generate**. Screen capture is manual. Windows encrypts a saved key for your user account, and API usage counts toward your Google project.

### Playing with the pets

| To… | Do this |
| --- | --- |
| Give a pet something to do | Right-click the pet on the desktop and choose an action. |
| Move a pet | Hold its body with the left mouse button, drag, and release. |
| Get your cursor back | Shake the mouse quickly or tap Esc. In Settings you can toggle cursor grabbing and pet dragging separately. |
| Offer food or a toy | Open Food & Toys and drag something onto the desktop. Try cheese, fish, a ball, or a ball of yarn. |
| Let pets play together | Show at least two pets. When idle, they may chase, wrestle, or pass a toy. |
| Quit | Choose Quit at the bottom of the controls. The × only closes the control window. |

### Notes and pictures

- **Close a note** by right-clicking the paper.
- **Close a picture** by right-clicking the picture itself.
- **Move either one** by left-dragging it after a pet puts it down. Double-click it to call a nearby idle pet to pick it up again.
- Add PNG, JPG, or GIF files to `photos/`, or select another local picture folder in the desktop settings.
- Write your own notes, one per line, in `tips/English.txt` (English) or `tips/我的便签.txt` (Chinese).
- Live weather and updates to Chinese sayings are optional. Choose month-based weather to play offline.

### What each animal does

- **Crow** collects copies of desktop icons to build a nest. Your files stay in place. Drag the nest to move it.
- **Dog** digs a hole and buries a bone. Once it’s buried, right-click the dog to send it back to dig it up.
- **Cat** slips under a desktop icon for a nap.
- **Mouse** digs a burrow in a corner, ducks inside, and peeks back out.

In Settings, you can choose which pets may do their special activities and whose progress carries over when you quit.

Inspired by [Desktop Goose](https://samperson.itch.io/desktop-goose).

---

## Desktop Pets（可自填 Gemini API Key）

乌鸦、小狗、小猫和老鼠住在你的 Windows 桌面上。它们会散步、打闹、叼来便签和图片，也会用各自的声音配上像素气泡聊天。日常行为和闲聊可以离线使用。

**[下载 Windows 便携版 ZIP](https://github.com/KalenUNA/desktop-pets/raw/refs/heads/main/Desktop%20Pets.zip)**

1. 下载后选「全部解压」。
2. 打开解压后的文件夹，双击 `desktop pets.exe`。
3. 点击任务栏右下角的乌鸦图标打开控制窗。找不到时，点托盘的上箭头。

### 可选的 Gemini 对白

- 打开「设置 → 桌宠聊天」，可以预览对白、调节聊天频率，或单独关闭对白语音。
- 要使用 Gemini，点「添加 Gemini API Key」并填入你自己的 [Google AI Studio Key](https://aistudio.google.com/apikey)。之后可以在同一处更换或删除。
- 点「用图片生成 Gemini 对白」，最多可选 5 张图，也可以加一两句操作说明。Gemini 4 Hydrogen 根据这组素材生成对白。
- 点击生成时，程序会发送你选中的图片和说明。图像由你手动选择。保存的 Key 由 Windows 用当前用户身份加密，用量计到你的 Google 项目。

### 常用操作

| 想做什么 | 怎么操作 |
| --- | --- |
| 让某只宠物出现或收起 | 点控制窗顶部的动物头像，再点一次就收起。 |
| 指挥某一只 | 右键桌面上的那只宠物，在「动作」里选择。 |
| 移动宠物 | 左键按住它的身体，拖到当前屏幕上想放的位置再松手。 |
| 从宠物嘴里挣脱鼠标 | 快速甩动鼠标，或轻按一下 Esc。 |
| 调整鼠标互动 | 打开「设置 → 鼠标互动」，分别开关「允许用鼠标拖动桌宠」和「允许桌宠叼住鼠标」。 |
| 喂食或给玩具 | 打开「食物与玩具」，把奶酪、鱼、皮球或毛线球等物品拖到桌面。 |
| 让几只一起玩 | 点亮两只或更多头像。空闲时它们会追逐、打闹或传玩具。 |
| 退出 | 点控制窗底部的「退出程序」。右上角的 × 只收起控制窗。 |

### 便签和图片

- **关便签**：在便签纸上单击右键。
- **关图片**：在图片上单击右键。
- **移动**：宠物放下便签或图片后，按住左键拖动。
- **让宠物再搬一次**：双击已经放下的便签或图片，附近空闲的宠物会来接。
- **换图片**：把 PNG、JPG 或 GIF 放进 `photos/`，也可以在「桌面 → 图片与便签」选择本机图片文件夹。
- **写便签**：中文写进 `tips/我的便签.txt`，英文写进 `tips/English.txt`，每行一句。
- **可选联网**：在「桌面 → 图片与便签」可开启中文口头禅更新；在「设置 → 室外天气」可以选城市、Windows 定位或仅按月份。

### 四只动物

- **乌鸦**会从桌面图标附近翻找材料筑巢。它叼走的是图标的样子，原文件仍在原处。按住鸟窝可以移动整个窝。
- **小狗**会刨坑埋骨头。右键小狗，埋过之后可以叫它「去挖回骨头」。
- **小猫**会找桌面图标，躲在下面打盹。
- **老鼠**会去墙角打洞，再钻进去或探出来。
- 在「设置 → 允许专属动作」里可以分别开关这四种行为。「退出后保留的进度」决定下次启动时是否接着上次玩。

玩法灵感来自 [Desktop Goose](https://samperson.itch.io/desktop-goose)。
