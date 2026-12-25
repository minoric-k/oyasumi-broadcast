using System;
using System.Collections.Generic;

namespace Night2155
{
    internal sealed class PendingBroadcast
    {
        public readonly int Slot;
        public readonly ScheduleSettings Settings;
        public readonly bool IsEnd;
        public readonly DateTime EndAt;
        public readonly DateTime ScheduledAt;

        public PendingBroadcast(int slot, ScheduleSettings settings, bool isEnd, DateTime day)
        {
            Slot = slot;
            Settings = settings;
            IsEnd = isEnd;
            EndAt = settings.EndAt(day);
            ScheduledAt = isEnd ? EndAt : day.AddMinutes(settings.WarningMinutes);
        }
    }

    internal sealed class BroadcastQueue
    {
        private readonly BroadcastSchedule[] schedules = {
            new BroadcastSchedule(), new BroadcastSchedule(), new BroadcastSchedule()
        };
        private readonly List<PendingBroadcast> pending = new List<PendingBroadcast>();

        public void Collect(DateTime now, ScheduleSettings[] settings)
        {
            pending.RemoveAll(item => !item.Settings.Matches(settings[item.Slot]) ||
                item.ScheduledAt < settings[item.Slot].BroadcastDay(now).AddMinutes(settings[item.Slot].WarningMinutes));
            for (int slot = 0; slot < schedules.Length; slot++)
            {
                ScheduleSettings setting = settings[slot];
                int due = schedules[slot].TakeDue(now, setting);
                if (due == 0)
                    continue;

                int currentSlot = slot;
                pending.RemoveAll(item => item.Slot == currentSlot);
                pending.Add(new PendingBroadcast(slot, setting, due == 2200, setting.BroadcastDay(now)));
            }
            pending.Sort((first, second) => {
                int order = first.ScheduledAt.CompareTo(second.ScheduledAt);
                return order != 0 ? order : first.Slot.CompareTo(second.Slot);
            });
        }

        public PendingBroadcast TakeNext()
        {
            return pending.Count == 0 ? null : TakeAt(0);
        }

        public PendingBroadcast TakeEndFor(int slot)
        {
            int index = pending.FindIndex(item => item.Slot == slot && item.IsEnd);
            return index < 0 ? null : TakeAt(index);
        }

        private PendingBroadcast TakeAt(int index)
        {
            PendingBroadcast next = pending[index];
            pending.RemoveAt(index);
            return next;
        }
    }
}
