#define NOMINMAX
#include <windows.h>
#include <shellapi.h>
#include <map>
#include <robuffer.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Foundation.Collections.h>
#include <winrt/Windows.Graphics.DirectX.h>
#include <winrt/Windows.Graphics.DirectX.Direct3D11.h>
#include <winrt/Windows.Graphics.Imaging.h>
#include <winrt/Windows.Media.h>
#include <winrt/Windows.Media.Core.h>
#include <winrt/Windows.Media.Miracast.h>
#include <winrt/Windows.Media.Playback.h>
#include <winrt/Windows.Storage.Streams.h>
#include <algorithm>
#include <atomic>
#include <chrono>
#include <mutex>
#include <string>
#include <thread>
#include <vector>
#include "PixelConversion.h"

using namespace winrt;
using namespace winrt::Windows::Foundation;
using namespace winrt::Windows::Graphics::DirectX;
using namespace winrt::Windows::Graphics::Imaging;
using namespace winrt::Windows::Media;
using namespace winrt::Windows::Media::Miracast;
using namespace winrt::Windows::Media::Playback;
using namespace winrt::Windows::Storage::Streams;

// The desktop API accepts a null view; a package and protocol registration are not required.
// No Connect window or desktop screenshots are used in this media path.
struct Receiver : implements<Receiver,winrt::Windows::Foundation::IInspectable> {


    MiracastReceiver receiver{nullptr};
    MiracastReceiverSession session{nullptr};
    MiracastReceiverSettings original{nullptr};
    MediaPlayer player{nullptr};
    VideoFrame gpu{nullptr},software{nullptr},blank{nullptr};
    winrt::handle control,video;
    winrt::handle stopped{CreateEventW(nullptr,TRUE,FALSE,nullptr)};
    std::mutex messages,frames;
    std::atomic<bool> closing{false},starting{false};
    std::atomic<unsigned> generation{0};
    std::wstring pipeName,controlName,name;
    int width=1280,height=720,fps=60,lastNaturalWidth=0,lastNaturalHeight=0;
    std::chrono::steady_clock::time_point lastFrame{};
    std::chrono::steady_clock::time_point statsStart=std::chrono::steady_clock::now();
    std::atomic<unsigned> callbacks{0};
    unsigned completedFrames=0;
    double readMs=0,convertMs=0,sendMs=0;
    bool settingsChanged=false,audioPlayback=false,followAspect=false;
    int maximumEdge=1280;

    void Configure(PWSTR commandLine) {
        int count=0; auto values=CommandLineToArgvW(commandLine,&count);
        if(!values) throw hresult_invalid_argument();
        try {
            std::map<std::wstring,std::wstring> options;
            for(int i=0;i+1<count;i+=2) options[values[i]]=values[i+1];
            pipeName=options.at(L"--pipe"); controlName=options.at(L"--control"); name=options.at(L"--name");
            width=std::stoi(options.at(L"--width")); height=std::stoi(options.at(L"--height")); fps=std::stoi(options.at(L"--fps"));
            maximumEdge=width;
            if(options.count(L"--follow")) {
                if(options[L"--follow"]!=L"0" && options[L"--follow"]!=L"1") throw hresult_invalid_argument();
                followAspect=options[L"--follow"]==L"1";
            }
            if(options.count(L"--audio")) {
                if(options[L"--audio"]!=L"0" && options[L"--audio"]!=L"1") throw hresult_invalid_argument();
                audioPlayback=options[L"--audio"]==L"1";
            }
            if(!ValidPipe(pipeName,L"LOCAL\\WirelessScreenVideo-") || !ValidPipe(controlName,L"LOCAL\\WirelessScreenControl-") ||
                name.empty() || name.size()>40 || !((width==960 && height==540)||(width==1280 && height==720)||(width==1920 && height==1080)) ||
                !(fps==0 || fps==30 || fps==60)) throw hresult_invalid_argument();
            for(wchar_t c:name) if(c<32 || c==L'"' || c==L'\\') throw hresult_invalid_argument();
        } catch(...) { LocalFree(values); throw; }
        LocalFree(values);
    }
    static bool ValidPipe(std::wstring const& value,std::wstring const& prefix) {
        if(value.rfind(prefix,0)!=0 || value.size()>160 || value.size()<prefix.size()+32) return false;
        for(size_t i=prefix.size();i<value.size();i++)
            if(!(value[i]>=L'0' && value[i]<=L'9') && !(value[i]>=L'a' && value[i]<=L'f') && value[i]!=L'-') return false;
        return true;
    }
    winrt::handle OpenPipe(std::wstring const& name,DWORD access,bool asynchronous=false) {
        std::wstring path=L"\\\\.\\pipe\\"+name;
        DWORD lastError=ERROR_PIPE_NOT_CONNECTED;
        for(int attempt=0;attempt<100 && !closing;attempt++) {
            CREATEFILE2_EXTENDED_PARAMETERS parameters{};
            parameters.dwSize=sizeof(parameters);
            parameters.dwFileFlags=asynchronous?FILE_FLAG_OVERLAPPED:0;
            HANDLE handle=CreateFile2(path.c_str(),access,0,OPEN_EXISTING,&parameters);
            if(handle!=INVALID_HANDLE_VALUE) return winrt::handle{handle};
            lastError=GetLastError();
            Sleep(50);
        }
        throw hresult_error(HRESULT_FROM_WIN32(lastError));
    }
    static bool WriteAll(HANDLE pipe,void const* data,size_t length,bool asynchronous=false) {
        auto bytes=static_cast<unsigned char const*>(data);
        winrt::handle event{asynchronous?CreateEventW(nullptr,TRUE,FALSE,nullptr):nullptr};
        while(length) {
            DWORD written=0;
            OVERLAPPED operation{}; operation.hEvent=event.get();
            if(event) ResetEvent(event.get());
            bool complete=WriteFile(pipe,bytes,static_cast<DWORD>(length),&written,asynchronous?&operation:nullptr)!=FALSE;
            if(!complete && asynchronous && GetLastError()==ERROR_IO_PENDING) complete=GetOverlappedResult(pipe,&operation,&written,TRUE)!=FALSE;
            if(!complete || !written) return false;
            bytes+=written; length-=written;
        }
        return true;
    }
    void Report(std::string const& message) noexcept {
        std::lock_guard<std::mutex> guard(messages);
        if(control) { auto line=message+"\n"; WriteAll(control.get(),line.data(),line.size(),true); }
    }
    fire_and_forget Start() {
        auto lifetime=get_strong();
        starting=true;
        co_await resume_background();
        try {
            control=OpenPipe(controlName,GENERIC_READ|GENERIC_WRITE,true);

            ReadCommands();
            receiver=MiracastReceiver();
            auto status=receiver.GetStatus();
            for(int attempt=0;attempt<40 && !closing && status.WiFiStatus()==MiracastReceiverWiFiStatus::MiracastSupportUndetermined;attempt++) {
                co_await resume_after(std::chrono::milliseconds(250));
                status=receiver.GetStatus();
            }
            if(status.WiFiStatus()!=MiracastReceiverWiFiStatus::MiracastSupported && status.WiFiStatus()!=MiracastReceiverWiFiStatus::MiracastSupportNotOptimized)
                throw hresult_error(E_FAIL,L"Wi-Fi Direct / Miracast is unavailable");
            if(status.ListeningStatus()!=MiracastReceiverListeningStatus::NotListening)
                throw hresult_error(E_FAIL,L"Close Windows Wireless Display and other Miracast receivers first");
            original=receiver.GetCurrentSettings();
            auto settings=receiver.GetCurrentSettings();
            settings.FriendlyName(name);
            settings.AuthorizationMethod(MiracastReceiverAuthorizationMethod::PinDisplayRequired);
            auto applied=receiver.DisconnectAllAndApplySettings(settings);
            if(applied.Status()==MiracastReceiverApplySettingsStatus::AccessDenied)
                throw hresult_error(E_ACCESSDENIED,L"Set Windows Projecting to this PC to Always Off, then retry");
            if(applied.Status()!=MiracastReceiverApplySettingsStatus::Success)
                throw hresult_error(E_FAIL,L"Cannot configure Miracast receiver");
            settingsChanged=true;
            session=receiver.CreateSession(nullptr);
            session.MaxSimultaneousConnections(1);
            session.ConnectionCreated([this](auto const&,MiracastReceiverConnectionCreatedEventArgs const& args) {
                auto pin=args.Pin();
                if(!pin.empty()) Report("PIN:"+to_string(pin));
                else Report("CONNECTED");
            });
            session.MediaSourceCreated([this](auto const&,MiracastReceiverMediaSourceCreatedEventArgs const& args) { OpenMedia(args); });
            session.Disconnected([this](auto const&,auto const&) { generation++; CloseVideo(); Report("DISCONNECTED"); });
            auto result=session.Start();
            if(result.Status()!=MiracastReceiverSessionStartStatus::Success) throw hresult_error(E_FAIL,L"Miracast session failed to start");
            if(!closing) Report("LISTENING");
        } catch(hresult_error const& error) {

            Report("ERROR:"+to_string(error.message())); Shutdown();
        }
        catch(...) { Report("ERROR:Receiver initialization failed"); Shutdown(); }
        starting=false;
    }
    fire_and_forget ReadCommands() {
        auto lifetime=get_strong();
        co_await resume_background();
        // The only command is STOP. Broken control IPC also stops reception.
        // Separate overlapped operations allow status/PIN writes while STOP
        // reads are pending. Synchronous duplex pipe handles serialize I/O.
        winrt::handle event{CreateEventW(nullptr,TRUE,FALSE,nullptr)};
        std::string command; char ch;
        while(!closing) {
            DWORD read=0; OVERLAPPED operation{}; operation.hEvent=event.get(); ResetEvent(event.get());
            bool complete=ReadFile(control.get(),&ch,1,&read,&operation)!=FALSE;
            if(!complete && GetLastError()==ERROR_IO_PENDING) complete=GetOverlappedResult(control.get(),&operation,&read,TRUE)!=FALSE;
            if(!complete || !read) break;
            if(ch=='\n') { if(command=="STOP") break; command.clear(); }
            else if(ch!='\r') { if(command.size()>16) break; command+=ch; }
        }
        Shutdown();
    }
    fire_and_forget OpenMedia(MiracastReceiverMediaSourceCreatedEventArgs args) {
        auto lifetime=get_strong(); auto deferral=args.GetDeferral(); unsigned token=++generation;
        co_await resume_background();
        try {
            CloseVideo();
            auto pipe=OpenPipe(pipeName,GENERIC_WRITE);
            if(closing || token!=generation) { deferral.Complete(); co_return; }
            auto next=MediaPlayer();
            next.RealTimePlayback(true);
            next.IsVideoFrameServerEnabled(true); next.IsMuted(!audioPlayback);
            next.VideoFrameAvailable([this,token](MediaPlayer const& source,auto const&) { OnFrame(source,token); });
            next.MediaFailed([this](auto const&,auto const&) { generation++; CloseVideo(); Report("ERROR:Miracast video decoding failed"); });
            {
                std::lock_guard<std::mutex> guard(frames);
                video=std::move(pipe);
                gpu=VideoFrame::CreateAsDirect3D11SurfaceBacked(DirectXPixelFormat::B8G8R8A8UIntNormalized,width,height);
                software=VideoFrame(BitmapPixelFormat::Bgra8,width,height);
                blank=VideoFrame(BitmapPixelFormat::Bgra8,width,height);
                std::vector<uint8_t> zero(static_cast<size_t>(width)*height*4,0);
                for(size_t i=3;i<zero.size();i+=4) zero[i]=255;
                Buffer buffer(static_cast<uint32_t>(zero.size())); buffer.Length(static_cast<uint32_t>(zero.size()));
                uint8_t* bytes=nullptr; check_hresult(buffer.as<::Windows::Storage::Streams::IBufferByteAccess>()->Buffer(&bytes));
                memcpy(bytes,zero.data(),zero.size()); blank.SoftwareBitmap().CopyFromBuffer(buffer);
                lastNaturalWidth=lastNaturalHeight=0;
                statsStart=std::chrono::steady_clock::now(); callbacks=0; completedFrames=0; readMs=convertMs=sendMs=0;
                player=next;
            }
            next.Source(args.MediaSource()); next.Play(); Report("CONNECTED");
        } catch(...) { Report("ERROR:Cannot open Miracast video stream"); CloseVideo(); }
        deferral.Complete();
    }
    void OnFrame(MediaPlayer const& source,unsigned token) noexcept {
        callbacks++;
        std::unique_lock<std::mutex> guard(frames,std::try_to_lock);
        if(!guard || closing || token!=generation || !video || !gpu) return;
        try {
            auto now=std::chrono::steady_clock::now();
            if(fps && std::chrono::duration<double>(now-lastFrame).count()<1.0/fps) return;
            lastFrame=now;
            int nw=static_cast<int>(source.PlaybackSession().NaturalVideoWidth());
            int nh=static_cast<int>(source.PlaybackSession().NaturalVideoHeight());
            if(nw<=0 || nh<=0 || nw>32768 || nh>32768) return;
            if(followAspect) {
                double scale=static_cast<double>(maximumEdge)/std::max(nw,nh);
                int nextWidth=std::max(2,static_cast<int>(nw*scale)/2*2);
                int nextHeight=std::max(2,static_cast<int>(nh*scale));
                if(nextWidth!=width || nextHeight!=height) {
                    width=nextWidth; height=nextHeight;
                    gpu=VideoFrame::CreateAsDirect3D11SurfaceBacked(DirectXPixelFormat::B8G8R8A8UIntNormalized,width,height);
                    software=VideoFrame(BitmapPixelFormat::Bgra8,width,height);
                }
            }
            if(!followAspect && (nw!=lastNaturalWidth || nh!=lastNaturalHeight)) {
                blank.CopyToAsync(gpu).get(); lastNaturalWidth=nw; lastNaturalHeight=nh;
            }
            lastNaturalWidth=nw; lastNaturalHeight=nh;
            float ratio=std::min(static_cast<float>(width)/nw,static_cast<float>(height)/nh);
            float w=nw*ratio,h=nh*ratio;
            source.CopyFrameToVideoSurface(gpu.Direct3DSurface(),followAspect?Rect{0,0,static_cast<float>(width),static_cast<float>(height)}:Rect{(width-w)/2,(height-h)/2,w,h});
            gpu.CopyToAsync(software).get();
            Buffer buffer(static_cast<uint32_t>(width*height*4)); buffer.Length(width*height*4);
            software.SoftwareBitmap().CopyToBuffer(buffer);
            uint8_t* bgra=nullptr; check_hresult(buffer.as<::Windows::Storage::Streams::IBufferByteAccess>()->Buffer(&bgra));
            auto copied=std::chrono::steady_clock::now();
            std::vector<uint8_t> uyvy(static_cast<size_t>(width)*height*2);
            BgraToUyvy(bgra,uyvy.data(),static_cast<size_t>(width)*height);
            auto converted=std::chrono::steady_clock::now();
            uint32_t header[]={0x314f5453,static_cast<uint32_t>(width),static_cast<uint32_t>(height),static_cast<uint32_t>(uyvy.size())};
            if((followAspect && !WriteAll(video.get(),header,sizeof(header))) || !WriteAll(video.get(),uyvy.data(),uyvy.size())) { video.close(); }
            auto sent=std::chrono::steady_clock::now();
            readMs+=std::chrono::duration<double,std::milli>(copied-now).count();
            convertMs+=std::chrono::duration<double,std::milli>(converted-copied).count();
            sendMs+=std::chrono::duration<double,std::milli>(sent-converted).count(); completedFrames++;
            double seconds=std::chrono::duration<double>(sent-statsStart).count();
            if(seconds>=2) {
                Report("STATS:events_fps="+std::to_string(callbacks.exchange(0)/seconds)+" output_fps="+std::to_string(completedFrames/seconds)+
                    " read_ms="+std::to_string(readMs/completedFrames)+" convert_ms="+std::to_string(convertMs/completedFrames)+" send_ms="+std::to_string(sendMs/completedFrames));
                statsStart=sent; completedFrames=0; readMs=convertMs=sendMs=0;
            }
        } catch(...) { video.close(); Report("ERROR:Miracast frame conversion failed"); }
    }
    void CloseVideo() noexcept {
        MediaPlayer old{nullptr};
        {
            std::lock_guard<std::mutex> guard(frames);
            video.close(); old=std::exchange(player,nullptr); gpu=nullptr; software=nullptr; blank=nullptr;
        }
        try { if(old) old.Close(); } catch(...) {}
    }
    fire_and_forget Shutdown() {
        auto lifetime=get_strong();
        if(closing.exchange(true)) co_return;
        generation++;
        co_await resume_background();
        while(starting) co_await resume_after(std::chrono::milliseconds(20));
        CloseVideo();
        try { if(session) { session.Close(); session=nullptr; } } catch(...) {}
        try {
            if(settingsChanged && receiver && original) {
                auto current=receiver.GetCurrentSettings();
                if(current.FriendlyName()==name) receiver.DisconnectAllAndApplySettings(original);
            }
        } catch(...) { Report("ERROR:Restore Miracast settings manually in Windows settings"); }
        SetEvent(stopped.get());
    }
};

int __stdcall wWinMain(HINSTANCE,HINSTANCE,PWSTR commandLine,int) {
    try {
        init_apartment();
        auto app=make_self<Receiver>();
        app->Configure(commandLine);
        app->Start();
        WaitForSingleObject(app->stopped.get(),INFINITE);
        return 0;
    } catch(...) { return 1; }
}
