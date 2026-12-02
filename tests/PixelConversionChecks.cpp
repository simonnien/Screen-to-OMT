#include "../receiver/PixelConversion.h"
#include <array>
#include <iostream>
#include <stdexcept>

int main() {
    std::array<uint8_t,8> blackWhite{0,0,0,255,255,255,255,255};
    std::array<uint8_t,4> result{};
    BgraToUyvy(blackWhite.data(),result.data(),2);
    if(result!=std::array<uint8_t,4>{128,16,128,235}) throw std::runtime_error("Black/white order or range changed");
    std::array<uint8_t,8> red{0,0,255,255,0,0,255,255};
    BgraToUyvy(red.data(),result.data(),2);
    if(result!=std::array<uint8_t,4>{102,63,240,63}) throw std::runtime_error("BT.709 red conversion failed");
    std::cout<<"PASS: BGRA to UYVY black/white detail, order, chroma and BT.709 red"<<std::endl;
}
