"""Limit capture rate without halving a jittering 60 Hz source."""


class FrameLimiter:
    def __init__(self, fps):
        if fps not in (0, 30, 60):
            raise ValueError("Unsupported frame rate")
        self.period = 1 / fps if fps else 0
        self.deadline = None

    def accept(self, now):
        if not self.period:
            return True
        if self.deadline is None:
            self.deadline = now + self.period
            return True
        if now + self.period * 0.05 < self.deadline:
            return False
        self.deadline = max(self.deadline + self.period, now)
        return True
