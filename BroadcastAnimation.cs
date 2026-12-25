using System;

namespace Night2155
{
    internal enum StoryScene
    {
        Playing, Clock, Surprised, SaveCue, Saving, Saved, Relieved,
        Desk, DeskClock, ReachPower, PressPower, ScreenOff, Stand, Walk, TakeCap, AtBed, Tuck, Sleep,
        LatePlaying, GuardianArrives, GuardianCrossed, LateSurprise, LatePower, LateOff, Run, HurryToBed, SafeSleep
    }

    internal sealed class StoryFrame
    {
        public readonly StoryScene Scene;
        public readonly int Milliseconds;
        public readonly int Step;

        public StoryFrame(StoryScene scene, int milliseconds, int step = 0)
        {
            Scene = scene;
            Milliseconds = milliseconds;
            Step = step;
        }
    }

    internal sealed class BroadcastAnimation
    {
        private static readonly BroadcastAnimation Advance = new BroadcastAnimation(true,
            F(StoryScene.Playing, 500), F(StoryScene.Playing, 500, 1),
            F(StoryScene.Clock, 1000), F(StoryScene.Surprised, 1000),
            F(StoryScene.SaveCue, 1000), F(StoryScene.Saving, 500), F(StoryScene.Saving, 500, 1),
            F(StoryScene.Saved, 1000), F(StoryScene.Relieved, 2000));

        private static readonly BroadcastAnimation End = new BroadcastAnimation(false,
            F(StoryScene.Desk, 500), F(StoryScene.Desk, 500, 1),
            F(StoryScene.DeskClock, 1000), F(StoryScene.ReachPower, 500),
            F(StoryScene.PressPower, 500), F(StoryScene.ScreenOff, 1000), F(StoryScene.Stand, 500),
            F(StoryScene.Walk, 500), F(StoryScene.Walk, 500, 1), F(StoryScene.Walk, 500, 2), F(StoryScene.Walk, 500, 3),
            F(StoryScene.TakeCap, 500), F(StoryScene.AtBed, 500), F(StoryScene.Tuck, 500), F(StoryScene.Sleep, 1500));

        private static readonly BroadcastAnimation Overdue = new BroadcastAnimation(false,
            F(StoryScene.LatePlaying, 1000), F(StoryScene.GuardianArrives, 500),
            F(StoryScene.GuardianCrossed, 1000), F(StoryScene.LateSurprise, 1000),
            F(StoryScene.LatePower, 500), F(StoryScene.LateOff, 500),
            F(StoryScene.Run, 250), F(StoryScene.Run, 250, 1), F(StoryScene.Run, 250, 2),
            F(StoryScene.Run, 250, 3), F(StoryScene.HurryToBed, 500),
            F(StoryScene.SafeSleep, 500), F(StoryScene.SafeSleep, 1500, 1));

        private readonly StoryFrame[] sequence;
        private readonly StoryFrame[] rest;
        private readonly bool replayOnce;
        public readonly int Duration;

        private BroadcastAnimation(bool replayOnce, params StoryFrame[] frames)
        {
            sequence = frames;
            this.replayOnce = replayOnce;
            foreach (StoryFrame frame in frames) Duration += frame.Milliseconds;
            StoryFrame last = frames[frames.Length - 1];
            rest = new[] { last, F(last.Scene, 1000, 2) };
        }

        public static BroadcastAnimation For(BroadcastKind kind)
        {
            switch (kind)
            {
                case BroadcastKind.Advance: return Advance;
                case BroadcastKind.Overdue: return Overdue;
                default: return End;
            }
        }

        public StoryFrame FrameAt(long milliseconds)
        {
            long elapsed = Math.Max(0, milliseconds);
            long story = elapsed;
            if (elapsed >= Duration)
            {
                if (replayOnce)
                {
                    if (elapsed >= 2L * Duration) return rest[0];
                    story -= Duration;
                }
                else return rest[(int)((elapsed - Duration) / 1000 % 2)];
            }
            foreach (StoryFrame frame in sequence)
            {
                if (story < frame.Milliseconds) return frame;
                story -= frame.Milliseconds;
            }
            return rest[0];
        }

        private static StoryFrame F(StoryScene scene, int milliseconds, int step = 0)
        {
            return new StoryFrame(scene, milliseconds, step);
        }
    }
}
