#include "OMTBridge.h"
#include "libomt.h"
#include <chrono>
#include <thread>
#include <vector>
#include <cstddef>
#include <sys/socket.h>
#include <netinet/in.h>
#include <unistd.h>
#include <algorithm>
#include <cerrno>
#include <cmath>

static_assert(sizeof(OMTMediaFrame)==112,"OMT frame ABI changed");
struct Sender { omt_send_t *handle; std::vector<uint8_t> black; };
static bool readAll(int fd,uint8_t *data,int length) {
    int used=0;
    while(used<length) { auto n=read(fd,data+used,length-used); if(n<0 && errno==EINTR) continue; if(n<=0) return false; used+=n; }
    return true;
}
int sto_audio_connect(int port) {
    if(port<1 || port>65535) return -1;
    for(int attempt=0;attempt<60;attempt++) {
        int fd=socket(AF_INET,SOCK_STREAM,0); if(fd<0) return -1;
        timeval timeout{0,250000}; setsockopt(fd,SOL_SOCKET,SO_RCVTIMEO,&timeout,sizeof(timeout));
        sockaddr_in address{}; address.sin_family=AF_INET; address.sin_port=htons(port); address.sin_addr.s_addr=htonl(INADDR_LOOPBACK);
        uint8_t dummy=1,codec[4]{};
        if(connect(fd,reinterpret_cast<sockaddr *>(&address),sizeof(address))==0 && readAll(fd,&dummy,1) && dummy==0) {
            timeout={3,0}; setsockopt(fd,SOL_SOCKET,SO_RCVTIMEO,&timeout,sizeof(timeout));
            if(readAll(fd,codec,4) && codec[0]==0 && codec[1]=='r' && codec[2]=='a' && codec[3]=='w') {
                timeout={0,0}; setsockopt(fd,SOL_SOCKET,SO_RCVTIMEO,&timeout,sizeof(timeout)); return fd;
            }
            close(fd); return -1;
        }
        close(fd); std::this_thread::sleep_for(std::chrono::milliseconds(100));
    }
    return -1;
}
int sto_audio_read(int fd,uint8_t *pcm) {
    uint8_t header[12]{}; if(!readAll(fd,header,12)) return 0;
    uint32_t length=uint32_t(header[8])<<24|uint32_t(header[9])<<16|uint32_t(header[10])<<8|header[11];
    if((header[0]&0xe0)!=0 || length==0 || length>4096 || length%4!=0 || !readAll(fd,pcm,length)) return 0;
    return static_cast<int>(length);
}
void sto_audio_shutdown(int fd) { if(fd>=0) shutdown(fd,SHUT_RDWR); }
void sto_audio_close(int fd) { if(fd>=0) close(fd); }
int sto_send_pcm16(void *opaque,const uint8_t *pcm,int length,int volume,int muted,int64_t timestamp) {
    if(!opaque || !pcm || length<4 || length>19200 || length%4 || volume<0 || volume>100) return 0;
    const int samples=length/4; std::vector<float> planar(samples*2);
    const float gain=muted?0:volume/(100.0f*32768.0f);
    for(int n=0;n<samples;n++) for(int c=0;c<2;c++) {
        int p=n*4+c*2; auto value=static_cast<int16_t>(uint16_t(pcm[p])|uint16_t(pcm[p+1])<<8);
        planar[c*samples+n]=value*gain;
    }
    OMTMediaFrame frame{}; frame.Type=OMTFrameType_Audio; frame.Codec=OMTCodec_FPA1; frame.Timestamp=timestamp;
    frame.SampleRate=48000; frame.Channels=2; frame.SamplesPerChannel=samples; frame.Data=planar.data(); frame.DataLength=samples*2*4;
    return omt_send(static_cast<Sender *>(opaque)->handle,&frame);
}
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
    omt_receive_destroy(receiver);
    auto audio=omt_receive_create(address,OMTFrameType_Audio,OMTPreferredVideoFormat_BGRA,OMTReceiveFlags_None);
    bool audioPassed=audio!=nullptr;
    std::vector<uint8_t> pcm(480*4);
    for(size_t p=0;p<pcm.size();p+=4) { pcm[p+1]=64; pcm[p+3]=224; }
    auto expectAudio=[&](int volume,int muted,float left,float right) {
        for(int attempt=0;attempt<100;attempt++) {
            sto_send_pcm16(opaque,pcm.data(),static_cast<int>(pcm.size()),volume,muted,timestamp());
            auto frame=omt_receive(audio,OMTFrameType_Audio,25);
            if(!frame || frame->Channels!=2 || frame->SampleRate!=48000 || frame->Codec!=OMTCodec_FPA1 || frame->DataLength!=frame->SamplesPerChannel*8) continue;
            auto samples=static_cast<float *>(frame->Data);
            if(std::abs(samples[0]-left)<0.0001f && std::abs(samples[frame->SamplesPerChannel]-right)<0.0001f) return true;
        }
        return false;
    };
    if(audio) {
        audioPassed=expectAudio(100,0,.5f,-.25f) && expectAudio(50,0,.25f,-.125f) && expectAudio(100,1,0,0) && expectAudio(0,0,0,0) && expectAudio(100,0,.5f,-.25f);
        omt_receive_destroy(audio);
    }
    // Exercise the framed scrcpy socket parser, including truncation and invalid lengths.
    int sockets[2]{}; bool packetPassed=socketpair(AF_UNIX,SOCK_STREAM,0,sockets)==0;
    if(packetPassed) {
        uint8_t packet[20]{}; packet[11]=8; packet[13]=64; packet[15]=224;
        write(sockets[0],packet,20); uint8_t decoded[4096]{};
        packetPassed=sto_audio_read(sockets[1],decoded)==8 && decoded[1]==64 && decoded[3]==224;
        packet[11]=3; write(sockets[0],packet,12);
        packetPassed=packetPassed && sto_audio_read(sockets[1],decoded)==0;
        sto_audio_shutdown(sockets[0]);
        packetPassed=packetPassed && sto_audio_read(sockets[1],decoded)==0;
        close(sockets[0]); close(sockets[1]);
    }
    sto_destroy(opaque);
    return black && red && finalBlack && audioPassed && packetPassed?0:3;
}
