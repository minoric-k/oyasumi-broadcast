using System;
using System.Collections.Generic;

namespace Night2155
{
    public enum BroadcastKind { None, Advance, End, Overdue }

    internal sealed class PendingBroadcast
    {
        public readonly int Slot;
        public readonly ScheduleSettings Settings;
        public readonly BroadcastKind Kind;
        public readonly DateTime Day;
        public readonly DateTime EndAt;
        public readonly DateTime ScheduledAt;

        public PendingBroadcast(int slot, ScheduleSettings settings, BroadcastKind kind, DateTime day)
        {
            Slot = slot;
            Settings = settings;
            Kind = kind;
            Day = day;
            EndAt = settings.EndAt(day);
            ScheduledAt = kind == BroadcastKind.Overdue ? settings.OverdueAt(day) :
                (kind == BroadcastKind.End ? EndAt : day.AddMinutes(settings.WarningMinutes));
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
            pending.RemoveAll(item => !item.Settings.SameTiming(settings[item.Slot]) ||
                now >= item.Settings.AvailableUntil(item.Day, item.Kind));
            for (int slot = 0; slot < schedules.Length; slot++)
            {
                ScheduleSettings setting = settings[slot];
                DateTime day;
                BroadcastKind due = schedules[slot].TakeDue(now, setting, out day);
                if (due == BroadcastKind.None)
                    continue;

                int currentSlot = slot;
                pending.RemoveAll(item => item.Slot == currentSlot && item.Day == day);
                pending.Add(new PendingBroadcast(slot, setting, due, day));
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

        public PendingBroadcast TakeEscalation(PendingBroadcast active)
        {
            if (active == null)
                return null;
            int index = pending.FindIndex(item => item.Slot == active.Slot && item.Day == active.Day &&
                item.Kind > active.Kind);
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
