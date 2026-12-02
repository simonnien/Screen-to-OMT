#include "OMTBridge.h"
#include "libomt.h"
#include <chrono>
#include <thread>
#include <vector>
#include <cstddef>

static_assert(sizeof(OMTMediaFrame)==112,"OMT frame ABI changed");
struct Sender { omt_send_t *handle; std::vector<uint8_t> black; };
void *sto_create(const char *name) {
    omt_setloggingfilename(nullptr);
    auto handle=omt_send_create(name,OMTQuality_Default);
    return handle?new Sender{handle,{}}:nullptr;
}
int sto_send_bgra(void *opaque,const uint8_t *pixels,int width,int height,int stride,int fps,int64_t timestamp) {
    if(!opaque || !pixels || width<2 || height<1 || stride<width*4 || fps<1) return 0;
    OMTMediaFrame frame{};
    frame.Type=OMTFrameType_Video; frame.Codec=OMTCodec_BGRA; frame.Timestamp=timestamp;
    frame.Width=width; frame.Height=height; frame.Stride=stride; frame.FrameRateN=fps; frame.FrameRateD=1;
    frame.AspectRatio=static_cast<float>(width)/height; frame.ColorSpace=OMTColorSpace_BT709;
    frame.Data=const_cast<uint8_t *>(pixels); frame.DataLength=stride*height;
    return omt_send(static_cast<Sender *>(opaque)->handle,&frame);
}
void sto_send_black(void *opaque,int width,int height,int fps,int64_t timestamp) {
    if(!opaque) return;
    auto &pixels=static_cast<Sender *>(opaque)->black;
    if(pixels.size()!=static_cast<size_t>(width)*height*4) {
        pixels.assign(static_cast<size_t>(width)*height*4,0);
        for(size_t p=3;p<pixels.size();p+=4) pixels[p]=255;
    }
    sto_send_bgra(opaque,pixels.data(),width,height,width*4,fps,timestamp);
}
void sto_destroy(void *opaque) {
    if(!opaque) return;
    auto sender=static_cast<Sender *>(opaque); omt_send_destroy(sender->handle); delete sender;
}
int sto_self_test(void) {
    auto opaque=sto_create("Screen to OMT Test"); if(!opaque) return 1;
    auto sender=static_cast<Sender *>(opaque); char address[1024]{};
    omt_send_getaddress(sender->handle,address,sizeof(address));
    auto receiver=omt_receive_create(address,OMTFrameType_Video,OMTPreferredVideoFormat_BGRA,OMTReceiveFlags_None);
    if(!receiver) { sto_destroy(opaque); return 2; }
    auto timestamp=[] { return std::chrono::duration_cast<std::chrono::nanoseconds>(std::chrono::steady_clock::now().time_since_epoch()).count()/100; };
    bool black=false,red=false,finalBlack=false;
    for(int i=0;i<100 && !black;i++) {
        sto_send_black(opaque,960,540,60,timestamp());
        auto frame=omt_receive(receiver,OMTFrameType_Video,50);
        black=frame && frame->Width==960 && frame->Height==540 && static_cast<uint8_t *>(frame->Data)[2]<10;
    }
    std::vector<uint8_t> pixels(960*540*4,0);
    for(size_t p=0;p<pixels.size();p+=4) { pixels[p+2]=230; pixels[p+3]=255; }
    for(int i=0;i<100 && !red;i++) {
        sto_send_bgra(opaque,pixels.data(),960,540,960*4,60,timestamp());
        auto frame=omt_receive(receiver,OMTFrameType_Video,50);
        red=frame && frame->Width==960 && frame->Height==540 && static_cast<uint8_t *>(frame->Data)[2]>180;
    }
    for(int i=0;i<100 && !finalBlack;i++) {
        sto_send_black(opaque,960,540,60,timestamp());
        auto frame=omt_receive(receiver,OMTFrameType_Video,50);
        finalBlack=frame && static_cast<uint8_t *>(frame->Data)[2]<10;
    }
    omt_receive_destroy(receiver); sto_destroy(opaque);
    return black && red && finalBlack?0:3;
}
