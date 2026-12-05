#pragma once

namespace zipcloud {

// Returns 0 on success. Fills out with a short GPU summary.
// Real GPU detection (NVML / DirectX) is TODO.
int gpu_summary(char *out, int out_size);

} // namespace zipcloud
