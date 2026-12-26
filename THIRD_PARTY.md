# Third-party components

This project uses the following external components at runtime. Their original authorship, copyright and license notices are retained with the components; these notices are not personal project configuration.

| Component | Upstream |
| --- | --- |
| UxPlay | https://github.com/FDH2/UxPlay |
| uxplay-windows | https://github.com/leapbtw/uxplay-windows |
| GStreamer | https://gstreamer.freedesktop.org/ |
| GStreamer GDP (LGPL-2.1-or-later) | https://gitlab.freedesktop.org/gstreamer/gstreamer/-/tree/1.28.1/subprojects/gst-plugins-bad/gst/gdp — [license](docs/GSTREAMER-GDP-LICENSE.txt), [pinned binary and source](docs/DEPENDENCIES.md) |
| Open Media Transport | https://github.com/openmediatransport |
| Python | https://www.python.org/ |
| windows-capture | https://pypi.org/project/windows-capture/ |
| NumPy | https://numpy.org/ |
| OpenCV | https://opencv.org/ |
| scrcpy（Apache-2.0）及所附 ADB、FFmpeg、SDL、libusb | https://github.com/Genymobile/scrcpy |

Downloaded runtimes are excluded from this source repository. When distributing a runtime bundle, retain all applicable upstream license and notice files and follow the respective distribution requirements.

Windows HTTP audio uses LAME 3.100 (LGPL v2 or later): https://lame.sourceforge.io/ — license: docs/LAME-LICENSE.txt; corresponding source/build patches are included under vendor/lame-source in complete Windows packages. See docs/FREESHOW_AUDIO_STREAM.md.
