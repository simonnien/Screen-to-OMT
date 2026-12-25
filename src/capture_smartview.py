"""Capture only a user-selected Smart View receiver window into a local pipe."""
import argparse
import json
import struct
import time
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

import cv2
import numpy as np
from windows_capture import WindowsCapture
from capture_timing import FrameLimiter


def make_frame(bgra, output_width=1280, output_height=720):
    height, width = bgra.shape[:2]
    ratio = min(output_width / width, output_height / height)
    resized_width = max(2, min(output_width, int(width * ratio) // 2 * 2))
    resized_height = max(1, min(output_height, int(height * ratio)))
    resized = cv2.resize(bgra, (resized_width, resized_height), interpolation=cv2.INTER_AREA)
    canvas = np.zeros((output_height, output_width, 4), dtype=np.uint8)
    canvas[:, :, 3] = 255
    x, y = (output_width - resized_width) // 2, (output_height - resized_height) // 2
    canvas[y:y + resized_height, x:x + resized_width] = resized
    return cv2.cvtColor(canvas, cv2.COLOR_BGRA2YUV_UYVY).tobytes()


def run():
    parser = argparse.ArgumentParser()
    parser.add_argument("--hwnd", type=int, required=True)
    parser.add_argument("--pipe", required=True)
    parser.add_argument("--report")
    parser.add_argument("--width", type=int, choices=(960,1280,1920), default=1280)
    parser.add_argument("--height", type=int, choices=(540,720,1080), default=720)
    parser.add_argument("--fps", type=int, choices=(0,30,60), default=60,
                        help="0 processes every frame supplied by Windows capture")
    parser.add_argument("--follow-aspect", action="store_true")
    parser.add_argument("--test-one-frame", action="store_true")
    args = parser.parse_args()
    if (args.width,args.height) not in ((960,540),(1280,720),(1920,1080)):
        parser.error("Unsupported video dimensions")
    # Keep the OS capture-border default. Explicit border control requires
    # newer Windows versions and breaks otherwise-supported Windows 10 PCs.
    capture = WindowsCapture(cursor_capture=False, draw_border=None,
                             monitor_index=None, window_hwnd=args.hwnd)
    limiter = FrameLimiter(args.fps)
    with open("\\\\.\\pipe\\" + args.pipe, "wb", buffering=0) as output:
        @capture.event
        def on_frame_arrived(frame, capture_control):
            now = time.monotonic()
            if not limiter.accept(now):
                return
            width, height = args.width, args.height
            if args.follow_aspect:
                source_height, source_width = frame.frame_buffer.shape[:2]
                scale = args.width / max(source_width, source_height)
                width = max(2, int(source_width * scale) // 2 * 2)
                height = max(2, int(source_height * scale))
            data = make_frame(frame.frame_buffer, width, height)
            if args.follow_aspect:
                data = struct.pack("<4sIII", b"STO1", width, height, len(data)) + data
            view = memoryview(data)
            while view:
                written = output.write(view)
                if not written:
                    raise RuntimeError("Video pipe closed")
                view = view[written:]
            if args.test_one_frame:
                if args.report:
                    Path(args.report).write_text(json.dumps({"bytes": len(data),
                        "width": width, "height": height}), encoding="utf-8")
                capture_control.stop()

        @capture.event
        def on_closed():
            pass

        capture.start()


if __name__ == "__main__":
    run()
