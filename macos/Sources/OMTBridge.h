#pragma once
#include <stdint.h>
#ifdef __cplusplus
extern "C" {
#endif
void *sto_create(const char *name);
int sto_send_bgra(void *sender, const uint8_t *pixels, int width, int height, int stride, int fps, int64_t timestamp);
void sto_send_black(void *sender, int width, int height, int fps, int64_t timestamp);
void sto_destroy(void *sender);
int sto_self_test(void);
#ifdef __cplusplus
}
#endif
