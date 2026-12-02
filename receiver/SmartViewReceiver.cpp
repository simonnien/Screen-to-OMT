#define NOMINMAX
#include <windows.h>
#include <robuffer.h>
#include <winrt/Windows.ApplicationModel.Activation.h>
#include <winrt/Windows.ApplicationModel.Core.h>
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
#include <winrt/Windows.Storage.h>
#include <winrt/Windows.UI.Core.h>
#include <winrt/Windows.UI.ViewManagement.h>
#include <algorithm>
#include <atomic>
#include <chrono>
#include <mutex>
#include <string>
#include <thread>
#include <vector>
#include "PixelConversion.h"

using namespace winrt;
using namespace winrt::Windows::ApplicationModel::Activation;
using namespace winrt::Windows::ApplicationModel::Core;
using namespace winrt::Windows::Foundation;
using namespace winrt::Windows::Graphics::DirectX;
using namespace winrt::Windows::Graphics::Imaging;
using namespace winrt::Windows::Media;
using namespace winrt::Windows::Media::Miracast;
using namespace winrt::Windows::Media::Playback;
using namespace winrt::Windows::Storage::Streams;
using namespace winrt::Windows::UI::Core;

static void StartupStatus(std::string const& text) noexcept {
    try {
        auto path=winrt::Windows::Storage::ApplicationData::Current().LocalFolder().Path()+L"\\startup-status.txt";
        winrt::handle file{CreateFile2(path.c_str(),GENERIC_WRITE,FILE_SHARE_READ,CREATE_ALWAYS,nullptr)};
        if(file.get()!=INVALID_HANDLE_VALUE) { DWORD written; WriteFile(file.get(),text.data(),static_cast<DWORD>(text.size()),&written,nullptr); }
        else file.detach();
    } catch(...) {}
}

// A packaged CoreApplicationView is required by the Miracast receiver API.
// No Connect window or desktop screenshots are used in this media path.
struct Receiver : implements<Receiver,IFrameworkViewSource,IFrameworkView> {
    CoreApplicationView view{nullptr};
    CoreWindow window{nullptr};
    MiracastReceiver receiver{nullptr};
    MiracastReceiverSession session{nullptr};
    MiracastReceiverSettings original{nullptr};
    MediaPlayer player{nullptr};
    VideoFrame gpu{nullptr},software{nullptr},blank{nullptr};
    winrt::handle control,video;
    std::mutex messages,frames;
    std::atomic<bool> closing{false},started{false},starting{false};
    std::atomic<unsigned> generation{0};
    std::wstring pipeName,controlName,name;
    int width=1280,height=720,fps=60,lastNaturalWidth=0,lastNaturalHeight=0;
    std::chrono::steady_clock::time_point lastFrame{};
    bool settingsChanged=false;

    IFrameworkView CreateView() { return *this; }
    void Initialize(CoreApplicationView const& applicationView) {
        StartupStatus("VIEW_INITIALIZED");
        view=applicationView;
        view.Activated([this](auto const&,IActivatedEventArgs const& args) {
            StartupStatus("PROTOCOL_ACTIVATED");
            window.Activate();
            if(args.Kind()!=ActivationKind::Protocol || started.exchange(true)) return;
            try {
                auto uri=args.as<ProtocolActivatedEventArgs>().Uri();
                if(uri.Host()!=L"start") throw hresult_error(E_INVALIDARG,L"Invalid activation host");
                auto query=uri.QueryParsed();
                pipeName=query.GetFirstValueByName(L"pipe");
                controlName=query.GetFirstValueByName(L"control");
                name=query.GetFirstValueByName(L"name");
                width=std::stoi(std::wstring(query.GetFirstValueByName(L"width")));
                height=std::stoi(std::wstring(query.GetFirstValueByName(L"height")));
                fps=std::stoi(std::wstring(query.GetFirstValueByName(L"fps")));
                if(!ValidPipe(pipeName,L"LOCAL\\WirelessScreenVideo-")) throw hresult_error(E_INVALIDARG,L"Invalid video pipe");
                if(!ValidPipe(controlName,L"LOCAL\\WirelessScreenControl-")) throw hresult_error(E_INVALIDARG,L"Invalid control pipe");
                if(name.empty() || name.size()>40 || !((width==960 && height==540)||(width==1280 && height==720)||(width==1920 && height==1080)) ||
                    !(fps==0 || fps==30 || fps==60)) throw hresult_error(E_INVALIDARG,L"Invalid video settings");
                for(wchar_t c:name) if(c<32) throw hresult_invalid_argument();
                StartupStatus("ACTIVATION_VALIDATED");
                try { winrt::Windows::UI::ViewManagement::ApplicationView::GetForCurrentView().Title(L"Smart View — "+name); } catch(...) {}
                Start();
            } catch(hresult_error const& error) { StartupStatus("ACTIVATION_ERROR:"+to_string(error.message())); Shutdown(); }
            catch(...) { StartupStatus("ACTIVATION_ERROR:invalid arguments"); Shutdown(); }
        });
    }
    void SetWindow(CoreWindow const& value) {
        StartupStatus("WINDOW_READY");
        window=value;
        window.Closed([this](auto const&,auto const&) { Shutdown(); });
    }
    void Load(hstring const&) {}
    void Run() { window.Dispatcher().ProcessEvents(CoreProcessEventsOption::ProcessUntilQuit); }
    void Uninitialize() {}
    static bool ValidPipe(std::wstring const& value,std::wstring const& prefix) {
        if(value.rfind(prefix,0)!=0 || value.size()>160 || value.size()<prefix.size()+32) return false;
        for(size_t i=prefix.size();i<value.size();i++)
            if(!(value[i]>=L'0' && value[i]<=L'9') && !(value[i]>=L'a' && value[i]<=L'f') && value[i]!=L'-') return false;
        return true;
    }
    winrt::handle OpenPipe(std::wstring const& name,DWORD access) {
        std::wstring path=L"\\\\.\\pipe\\"+name;
        DWORD lastError=ERROR_PIPE_NOT_CONNECTED;
        for(int attempt=0;attempt<100 && !closing;attempt++) {
            HANDLE handle=CreateFile2(path.c_str(),access,0,OPEN_EXISTING,nullptr);
            if(handle!=INVALID_HANDLE_VALUE) return winrt::handle{handle};
            lastError=GetLastError();
            Sleep(50);
        }
        throw hresult_error(HRESULT_FROM_WIN32(lastError));
    }
    static bool WriteAll(HANDLE pipe,void const* data,size_t length) {
        auto bytes=static_cast<unsigned char const*>(data);
        while(length) {
            DWORD written=0;
            if(!WriteFile(pipe,bytes,static_cast<DWORD>(length),&written,nullptr) || !written) return false;
            bytes+=written; length-=written;
        }
        return true;
    }
    void Report(std::string const& message) noexcept {
        std::lock_guard<std::mutex> guard(messages);
        if(control) { auto line=message+"\n"; WriteAll(control.get(),line.data(),line.size()); }
    }
    fire_and_forget Start() {
        auto lifetime=get_strong();
        starting=true;
        co_await resume_background();
        try {
            control=OpenPipe(controlName,GENERIC_READ|GENERIC_WRITE);
            StartupStatus("CONTROL_CONNECTED");
            ReadCommands();
            receiver=MiracastReceiver();
            auto status=co_await receiver.GetStatusAsync();
            if(status.WiFiStatus()!=MiracastReceiverWiFiStatus::MiracastSupported && status.WiFiStatus()!=MiracastReceiverWiFiStatus::MiracastSupportNotOptimized)
                throw hresult_error(E_FAIL,L"Wi-Fi Direct / Miracast is unavailable");
            if(status.ListeningStatus()!=MiracastReceiverListeningStatus::NotListening)
                throw hresult_error(E_FAIL,L"Close Windows Wireless Display and other Miracast receivers first");
            original=co_await receiver.GetCurrentSettingsAsync();
            auto settings=co_await receiver.GetCurrentSettingsAsync();
            settings.FriendlyName(name);
            settings.AuthorizationMethod(MiracastReceiverAuthorizationMethod::PinDisplayRequired);
            auto applied=co_await receiver.DisconnectAllAndApplySettingsAsync(settings);
            if(applied.Status()!=MiracastReceiverApplySettingsStatus::Success) throw hresult_error(E_ACCESSDENIED,L"Cannot configure Miracast receiver");
            settingsChanged=true;
            session=co_await receiver.CreateSessionAsync(view);
            session.MaxSimultaneousConnections(1);
            session.ConnectionCreated([this](auto const&,MiracastReceiverConnectionCreatedEventArgs const& args) {
                auto pin=args.Pin();
                if(!pin.empty()) Report("PIN:"+to_string(pin));
                else Report("CONNECTED");
            });
            session.MediaSourceCreated([this](auto const&,MiracastReceiverMediaSourceCreatedEventArgs const& args) { OpenMedia(args); });
            session.Disconnected([this](auto const&,auto const&) { generation++; CloseVideo(); Report("DISCONNECTED"); });
            auto result=co_await session.StartAsync();
            if(result.Status()!=MiracastReceiverSessionStartStatus::Success) throw hresult_error(E_FAIL,L"Miracast session failed to start");
            if(!closing) { StartupStatus("LISTENING"); Report("LISTENING"); }
        } catch(hresult_error const& error) {
            char text[64]; sprintf_s(text,"RECEIVER_ERROR:0x%08X",static_cast<unsigned>(error.code())); StartupStatus(text);
            Report("ERROR:"+to_string(error.message())); Shutdown();
        }
        catch(...) { Report("ERROR:Receiver initialization failed"); Shutdown(); }
        starting=false;
    }
    fire_and_forget ReadCommands() {
        auto lifetime=get_strong();
        co_await resume_background();
        // The only command is STOP. Broken control IPC also stops reception.
        std::string command; char ch; DWORD read;
        while(!closing && ReadFile(control.get(),&ch,1,&read,nullptr) && read) {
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
            next.IsVideoFrameServerEnabled(true); next.IsMuted(true);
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
                player=next;
            }
            next.Source(args.MediaSource()); next.Play(); Report("CONNECTED");
        } catch(...) { Report("ERROR:Cannot open Miracast video stream"); CloseVideo(); }
        deferral.Complete();
    }
    void OnFrame(MediaPlayer const& source,unsigned token) noexcept {
        std::unique_lock<std::mutex> guard(frames,std::try_to_lock);
        if(!guard || closing || token!=generation || !video || !gpu) return;
        try {
            auto now=std::chrono::steady_clock::now();
            if(fps && std::chrono::duration<double>(now-lastFrame).count()<1.0/fps) return;
            lastFrame=now;
            int nw=static_cast<int>(source.PlaybackSession().NaturalVideoWidth());
            int nh=static_cast<int>(source.PlaybackSession().NaturalVideoHeight());
            if(!nw || !nh) return;
            if(nw!=lastNaturalWidth || nh!=lastNaturalHeight) {
                blank.CopyToAsync(gpu).get(); lastNaturalWidth=nw; lastNaturalHeight=nh;
            }
            float ratio=std::min(static_cast<float>(width)/nw,static_cast<float>(height)/nh);
            float w=nw*ratio,h=nh*ratio;
            source.CopyFrameToVideoSurface(gpu.Direct3DSurface(),Rect{(width-w)/2,(height-h)/2,w,h});
            gpu.CopyToAsync(software).get();
            Buffer buffer(static_cast<uint32_t>(width*height*4)); buffer.Length(width*height*4);
            software.SoftwareBitmap().CopyToBuffer(buffer);
            uint8_t* bgra=nullptr; check_hresult(buffer.as<::Windows::Storage::Streams::IBufferByteAccess>()->Buffer(&bgra));
            std::vector<uint8_t> uyvy(static_cast<size_t>(width)*height*2);
            BgraToUyvy(bgra,uyvy.data(),static_cast<size_t>(width)*height);
            if(!WriteAll(video.get(),uyvy.data(),uyvy.size())) { video.close(); }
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
                auto current=co_await receiver.GetCurrentSettingsAsync();
                if(current.FriendlyName()==name) co_await receiver.DisconnectAllAndApplySettingsAsync(original);
            }
        } catch(...) { Report("ERROR:Restore Miracast settings manually in Windows settings"); }
        try { co_await window.Dispatcher().RunAsync(CoreDispatcherPriority::Normal,[]{ CoreApplication::Exit(); }); } catch(...) {}
    }
};

int __stdcall wWinMain(HINSTANCE,HINSTANCE,PWSTR,int) {
    try {
        // CoreApplication creates its own UI view thread; its entry thread is MTA.
        init_apartment();
        StartupStatus("ENTRY_INITIALIZED");
        CoreApplication::Run(make<Receiver>());
        return 0;
    } catch(...) {
        char text[64]; sprintf_s(text,"STARTUP_ERROR:0x%08X",static_cast<unsigned>(to_hresult()));
        StartupStatus(text);
        return 1;
    }
}
