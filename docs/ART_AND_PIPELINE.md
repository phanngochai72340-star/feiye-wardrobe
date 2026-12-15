# 美术设计手记与离线 AI 视频制作管线

本文档记录绯夜五套原创角色的视觉设定、定妆提示词以及本机 8 GB 显存可复现的全离线 60 fps 首尾闭环视频管线（对应 `scripts/pipeline/` 下的完整脚本）。

---

## 一、视觉设计手记

- 构图原则：日常阅读与 CLI 交互区域在左，人物表演与轮廓光集中在右；支持一键 `F` 隐藏控件居中展示；纯壁纸模式零文字、零按钮、零水印。
- 五套原创造型顺序：**B 黑天鹅 → H2 玄金夜宴 → A 午夜来信 → D 翡翠夜曲 → E 绯红**（均为原创成年女性角色，深色摄影棚布光）。

| 色彩语义 | 色值 | 用途 |
|---|---|---|
| 墨夜 | `#100e18` | 窗口与暗调舞台底色 |
| 霜白 | `#f7f1ed` | 主标题与正文 |
| 浅绢 | `#c7becb` | 次要说明文字 |
| 玫瑰石 | `#d79baa` | 焦点选中与交互高光 |
| 流金 | `#edc899` | 玄金夜宴主题光晕 |

---

## 二、离线 60 fps 视频管线（8 GB 显存安全规格）

所有成品视频均为 **H.264、恒定 60 fps、`yuv420p`、电视范围（`tv`）、BT.709、单视频流、无音轨**，可完全在本地消费级显卡（如 RTX 4060 Laptop 8 GB）复现，不依赖云端视频接口。

### 管线步骤与脚本映射

1. **模型拉取（`scripts/pipeline/get_models.py`）**
   - 8 MB HTTP Range 多线程断点续传 + SHA-256 校验，按需下载：
     - Wan 2.2 I2V A14B LightX2V 4-step 高/低噪 GGUF (`Q4_K_S`)
     - UMT5-XXL 文本编码器 (`Q4_K_M`)
     - Wan 2.1 VAE (`wan21.safetensors`，16 通道潜空间)
2. **首尾帧闭环原片生成（`scripts/pipeline/generate.py`）**
   - 推理引擎：`stable-diffusion.cpp` CUDA (`sd-cli.exe`)
   - 使用首尾同图 FLF2V 约束（`-i <id>.png --end-img <id>.png`）消除倒放回弹感；
   - LightX2V 4 步蒸馏精确 Sigma 调度：`--cfg-scale 1 --sampling-method euler --steps 2 --high-noise-steps 2 --flow-shift 5 --sigmas 1.0,0.9375,0.833333,0.625,0.0`；
   - 8 GB 显存安全规格：`-W 512 -H 768 --video-frames 53 --fps 16 --vae-tiling --vae-tile-size 256x256 --params-backend disk --max-vram 0.0 --sage-attn --disable-prefetch --lossless`（峰值显存约 `7.1 GB`）。
3. **超分融合与两级 2× RIFE 60 fps 插帧（`scripts/pipeline/finish_v2.py`）**
   - 使用 `realesrgan-ncnn-vulkan` (`realesrgan-x4plus`) 4× 超分后与 Lanczos 放大原片按 `0.22 / 0.78` 融合至 `1024×1536`（避免叠加 `unsharp` 引发睫毛闪烁）；
   - 边缘参考色调稳流 + 末帧向首帧 50% 收敛闭环形成 54 帧序列；
   - 连续两次 `rife-ncnn-vulkan` (`rife-v4.6`) `2×` 递进补帧（`54 → 108` 取 107 帧，再 `107 → 214` 取 **212 帧**，避免非 2 次幂单次倍率导致步距抖动）。
4. **头部时域稳像与四帧清晰度相位均衡（`scripts/pipeline/refine_video.py`）**
   - 使用 OpenCV `DISOpticalFlow` 对头部包围框对齐循环邻帧，按误差与帧距加权融合并在眨眼等大形变处保持原帧，同时平抑 RIFE 插帧导致的每 4 帧周期锐度起伏（将五套平均清晰度起伏从 `20.84%` 降至 `9.54%`）。
5. **横版环境光扩边与散焦转场（`scripts/pipeline/landscape_v2.py`）**
   - 将 `1024×1536` 竖版放置于 `2560×1600` 右侧并向左侧扩展造型专属暗调环境光；
   - 轮换拼接采用两端递增高斯散焦 + 中间仅 6 帧（`0.10s`）交叉，生成 **970 帧（16.17s）** 无重影无缝循环横版母版。
6. **色彩元数据注入与客观质检（`scripts/pipeline/tag_release.py`、`inspect_motion.py`）**
   - `-c:v copy` 无损写入 `color_range=tv` 与 BT.709 `colr` atom；
   - 基于 MediaPipe 478 人脸关键点对齐测量清晰度起伏、眼部/面部闪烁 P95 与首尾帧差，详细指标见 [docs/QUALITY_REPORT.md](QUALITY_REPORT.md)。

---

## 三、原创角色定妆提示词摘要

所有定妆原图均为 `1024 × 1536`（2:3 竖幅）、冷暗石墨灰摄影棚无缝背景、85mm 平视人像镜头、真实电影感棚拍布光，无文字、标志与水印：

- **B · 黑天鹅（Velvet）**：丝绒与缎面交织的黑色无肩带心形领高定晚礼服，黑色歌剧长手套、黑丝绒鸽血红宝石颈环与同色耳坠，紫黑背景配蓝紫与玫瑰色发丝轮廓光。
- **H2 · 玄金夜宴（Gilt）**：甜美明媚东方鹅蛋脸、浅酒窝、法式空气碎刘海与金凤凰流苏耳坠，黑金龙纹刺绣旗袍与黑色羽毛披肩，金色轮廓光。
- **A · 午夜来信（Midnight）**：白色珠光真丝衬衫配黑色丝缎领带、高腰黑色小羊皮包臀裙、银色细框无底边眼镜，冷银蓝发丝轮廓光。
- **D · 翡翠夜曲（Jade）**：孔雀墨绿色提花无袖旗袍配香槟金滚边与玉兰花刺绣，低发髻插玉簪与祖母绿流苏耳坠，侧身回眸配琥珀色与墨绿色双轮廓光。
- **E · 绯红（Garnet）**：石榴酒红色斜肩垂坠荡领丝绸缎面晚礼服，侧分黑长卷发与红宝石水滴耳坠、锁骨钻链，右后方克制玫瑰红轮廓光。
