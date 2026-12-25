using System;
using System.Collections.Generic;
using Night2155;

public static class AnimationTests
{
    public static void Run()
    {
        AssertSequence(BroadcastKind.Advance, StoryScene.Playing, StoryScene.Clock, StoryScene.Surprised,
            StoryScene.SaveCue, StoryScene.Saving, StoryScene.Saved, StoryScene.Relieved);
        AssertSequence(BroadcastKind.End, StoryScene.Desk, StoryScene.DeskClock, StoryScene.ReachPower,
            StoryScene.PressPower, StoryScene.ScreenOff, StoryScene.Stand, StoryScene.Walk,
            StoryScene.TakeCap, StoryScene.AtBed, StoryScene.Tuck, StoryScene.Sleep);
        AssertSequence(BroadcastKind.Overdue, StoryScene.LatePlaying, StoryScene.GuardianArrives,
            StoryScene.GuardianCrossed, StoryScene.LateSurprise, StoryScene.LatePower, StoryScene.LateOff,
            StoryScene.Run, StoryScene.HurryToBed, StoryScene.SafeSleep);

        var notice = BroadcastAnimation.For(BroadcastKind.Advance);
        Require(notice.FrameAt(notice.Duration).Scene == StoryScene.Playing, "Advance should replay once");
        Require(notice.FrameAt(2 * notice.Duration).Scene == StoryScene.Relieved &&
            notice.FrameAt(20000).Scene == StoryScene.Relieved, "Advance should hold the save result after replay");

        foreach (var kind in new[] { BroadcastKind.End, BroadcastKind.Overdue })
        {
            var story = BroadcastAnimation.For(kind);
            var asleep = kind == BroadcastKind.End ? StoryScene.Sleep : StoryScene.SafeSleep;
            for (int time = story.Duration; time < story.Duration + 9000; time += 250)
                Require(story.FrameAt(time).Scene == asleep, "A completed story must stay at bedtime");
            Require(!ReferenceEquals(story.FrameAt(story.Duration), story.FrameAt(story.Duration + 1000)),
                "The sleeping hold needs a discrete breathing frame");
        }
        Require(FuriganaText.FormatMinutes(1) == "{1分|いっぷん}" &&
            FuriganaText.FormatMinutes(8) == "{8分|はっぷん}" &&
            FuriganaText.FormatMinutes(10) == "{10分|じゅっぷん}" &&
            FuriganaText.FormatMinutes(21) == "{21分|にじゅういっぷん}" &&
            FuriganaText.FormatMinutes(30) == "{30分|さんじゅっぷん}", "The minute readings are incorrect");
        Console.WriteLine("Furigana readings passed.");
        Console.WriteLine("All storyboard orders, frame boundaries, and closing loops passed.");
    }

    private static void AssertSequence(BroadcastKind kind, params StoryScene[] expected)
    {
        var storyboard = BroadcastAnimation.For(kind);
        Require(storyboard.Duration >= 6000 && storyboard.Duration <= 10000, "Story duration must be 6–10 seconds");
        var scenes = new List<StoryScene>();
        int time = 0;
        int quickFrames = 0;
        while (time < storyboard.Duration)
        {
            StoryFrame frame = storyboard.FrameAt(time);
            if (scenes.Count == 0 || scenes[scenes.Count - 1] != frame.Scene)
                scenes.Add(frame.Scene);
            int duration = frame.Milliseconds;
            Require(duration == 250 || (duration >= 500 && duration <= 2000 && duration % 500 == 0),
                "The frame must be 250 ms, 500 ms, or a longer hold");
            if (duration == 250)
            {
                quickFrames++;
                Require(frame.Scene == StoryScene.Run, "4 fps is used for the run");
            }
            Require(ReferenceEquals(frame, storyboard.FrameAt(time + duration - 1)), "Frame changed before its hold elapsed");
            if (time + duration < storyboard.Duration)
                Require(!ReferenceEquals(frame, storyboard.FrameAt(time + duration)), "Frame did not advance on time");
            time += duration;
        }
        Require(time == storyboard.Duration && scenes.Count == expected.Length, "Wrong number of scenes");
        for (int index = 0; index < expected.Length; index++)
            Require(scenes[index] == expected[index], kind + " has a scene out of order");
        Require(quickFrames == (kind == BroadcastKind.Overdue ? 4 : 0), "Wrong number of fast frames");
    }

    private static void Require(bool expected, string message)
    {
        if (!expected) throw new Exception(message);
    }
}
