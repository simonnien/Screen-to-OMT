#pragma once
#include <stdint.h>
#ifdef __cplusplus
extern "C" {
#endif
void *sto_create(const char *name);
int sto_send_bgra(void *sender, const uint8_t *pixels, int width, int height, int stride, int fps, int64_t timestamp);
void sto_send_black(void *sender, int width, int height, int fps, int64_t timestamp);
void sto_destroy(void *sender);
int sto_send_pcm16(void *sender, const uint8_t *pcm, int length, int volume, int muted, int64_t timestamp);
int sto_audio_connect(int port);
int sto_audio_read(int socket, uint8_t *pcm);
void sto_audio_shutdown(int socket);
void sto_audio_close(int socket);
int sto_self_test(void);
#ifdef __cplusplus
}
#endif
