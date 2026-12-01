#pragma once
#include <cstddef>
#include <cstdint>
#include <algorithm>

inline void BgraToUyvy(uint8_t const* bgra,uint8_t* uyvy,std::size_t pixels) {
    auto clip=[](int value){ return static_cast<uint8_t>(std::clamp(value,0,255)); };
    for(std::size_t p=0;p<pixels;p+=2) {
        auto j=p*4,i=p*2;
        int b=(bgra[j]+bgra[j+4])/2,g=(bgra[j+1]+bgra[j+5])/2,r=(bgra[j+2]+bgra[j+6])/2;
        uyvy[i]=clip(((-26*r-87*g+112*b+128)>>8)+128);
        uyvy[i+1]=clip(((47*bgra[j+2]+157*bgra[j+1]+16*bgra[j]+128)>>8)+16);
        uyvy[i+2]=clip(((112*r-102*g-10*b+128)>>8)+128);
        uyvy[i+3]=clip(((47*bgra[j+6]+157*bgra[j+5]+16*bgra[j+4]+128)>>8)+16);
    }
}
