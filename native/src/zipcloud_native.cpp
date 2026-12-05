#include "zipcloud_native.h"
#include <cstring>

namespace zipcloud {

int gpu_summary(char *out, int out_size) {
    if (out == nullptr || out_size <= 0) {
        return -1;
    }
    const char *msg = "gpu: not detected in this build (NVML TODO)";
    std::strncpy(out, msg, static_cast<size_t>(out_size - 1));
    out[out_size - 1] = '\0';
    return 0;
}

} // namespace zipcloud
