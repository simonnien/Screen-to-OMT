import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "src"))
from capture_timing import FrameLimiter


class TimingChecks(unittest.TestCase):
    def test_sixty_hz_with_arrival_jitter(self):
        limiter = FrameLimiter(60)
        accepted = sum(limiter.accept(i / 60 + (0.0003 if i % 2 else 0)) for i in range(600))
        self.assertEqual(accepted, 600)

    def test_limit_120_to_60(self):
        limiter = FrameLimiter(60)
        self.assertEqual(sum(limiter.accept(i / 120) for i in range(1200)), 600)

    def test_maximum_keeps_all_frames(self):
        limiter = FrameLimiter(0)
        self.assertTrue(all(limiter.accept(i / 120) for i in range(1200)))

    def test_recovers_after_pause(self):
        limiter = FrameLimiter(30)
        self.assertTrue(limiter.accept(0))
        self.assertTrue(limiter.accept(100))
        self.assertTrue(limiter.accept(100 + 1 / 30))


if __name__ == "__main__":
    unittest.main()
