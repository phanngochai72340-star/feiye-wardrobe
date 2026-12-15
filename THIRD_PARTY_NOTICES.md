# Third-Party Notices

本项目（绯夜 · Feiye Wardrobe）在运行时和离线视频制作管线中使用或参考了以下优秀的开源项目与组件。各第三方组件均按其各自许可证授权。

## 运行时内嵌 / 依赖组件

### 1. xterm.js & Addons
- **组件**：`@xterm/xterm` (6.0.0)、`@xterm/addon-fit` (0.11.0)、`@xterm/addon-unicode11` (0.9.0)
- **项目地址**：<https://github.com/xtermjs/xterm.js>
- **许可证**：MIT License
- **随仓库附带许可文件**：
  - `src/web/site/lib/xterm.LICENSE.txt`
  - `src/web/site/lib/addon-fit.LICENSE.txt`
  - `src/web/site/lib/addon-unicode11.LICENSE.txt`

### 2. Microsoft Edge WebView2 SDK
- **组件**：`Microsoft.Web.WebView2` (1.0.4370.26)
- **项目地址**：<https://learn.microsoft.com/en-us/microsoft-edge/webview2/>
- **许可证**：Microsoft Software License Terms (WebView2 SDK)

### 3. .NET 10 Runtime / Windows Desktop SDK
- **项目地址**：<https://github.com/dotnet/runtime>
- **许可证**：MIT License

---

## 离线视频制作与评测管线工具（未包含二进制权重，按需自行下载）

| 项目 | 用途 | 许可证 | 项目地址 |
|---|---|---|---|
| **stable-diffusion.cpp** | 本地 CUDA Wan 2.2 14B 推理引擎 | MIT License | <https://github.com/leejet/stable-diffusion.cpp> |
| **Wan 2.2 / LightX2V GGUF** | 首尾帧闭环（FLF2V）人物动作生成权重 | Apache-2.0 | <https://huggingface.co/jayn7/WAN2.2-I2V_A14B-DISTILL-LIGHTX2V-4STEP-GGUF> |
| **Real-ESRGAN NCNN Vulkan** | `realesrgan-x4plus` 离线超分辨率 | BSD-3-Clause | <https://github.com/xinntao/Real-ESRGAN> |
| **RIFE NCNN Vulkan** | `rife-v4.6` 60 fps 光流插帧 | MIT License | <https://github.com/nihui/rife-ncnn-vulkan> |
| **FFmpeg** | 视频封装、转场与 BT.709 色彩元数据注入 | LGPL / GPL | <https://ffmpeg.org/> |
| **OpenCV / NumPy / SciPy** | `DISOpticalFlow` 头部时域稳像与清晰度评测 | Apache-2.0 / BSD-3-Clause | <https://opencv.org/> |
| **Google MediaPipe** | 478 点人脸网格对齐与闪烁量化验收 | Apache-2.0 | <https://github.com/google-ai-edge/mediapipe> |
| **Playwright** | 20 档极窄视口与前端容错自动化回归测试 | Apache-2.0 | <https://playwright.dev/> |
