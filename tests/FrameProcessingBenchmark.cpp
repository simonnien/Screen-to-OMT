#define NOMINMAX
#include <windows.h>
#include <robuffer.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Graphics.DirectX.h>
#include <winrt/Windows.Graphics.DirectX.Direct3D11.h>
#include <winrt/Windows.Graphics.Imaging.h>
#include <winrt/Windows.Media.h>
#include <winrt/Windows.Storage.Streams.h>
#include <chrono>
#include <iostream>
#include <vector>
#include "../receiver/PixelConversion.h"

using namespace winrt;
using namespace winrt::Windows::Media;
using namespace winrt::Windows::Graphics::Imaging;
using namespace winrt::Windows::Graphics::DirectX;
using namespace winrt::Windows::Storage::Streams;
int main() {
    init_apartment();
    try {
        for(int width:{1280,1920}) {
            int height=width*9/16, count=60;
            auto gpu=VideoFrame::CreateAsDirect3D11SurfaceBacked(DirectXPixelFormat::B8G8R8A8UIntNormalized,width,height);
            VideoFrame software(BitmapPixelFormat::Bgra8,width,height);
            software.CopyToAsync(gpu).get();
            double readback=0,conversion=0;
            for(int i=0;i<count;i++) {
                auto start=std::chrono::steady_clock::now();
                gpu.CopyToAsync(software).get();
                Buffer buffer(width*height*4); buffer.Length(width*height*4);
                software.SoftwareBitmap().CopyToBuffer(buffer);
                uint8_t* bytes=nullptr;
                check_hresult(buffer.as<::Windows::Storage::Streams::IBufferByteAccess>()->Buffer(&bytes));
                auto copied=std::chrono::steady_clock::now();
                std::vector<uint8_t> output(static_cast<size_t>(width)*height*2);
                BgraToUyvy(bytes,output.data(),static_cast<size_t>(width)*height);
                auto end=std::chrono::steady_clock::now();
                readback+=std::chrono::duration<double,std::milli>(copied-start).count();
                conversion+=std::chrono::duration<double,std::milli>(end-copied).count();
            }
            std::cout<<width<<"x"<<height<<" readback_ms="<<readback/count<<" conversion_ms="<<conversion/count
                <<" processing_fps="<<count*1000/(readback+conversion)<<std::endl;
        }
        return 0;
    } catch(hresult_error const& error) { std::cerr<<to_string(error.message())<<std::endl; return 1; }
}
