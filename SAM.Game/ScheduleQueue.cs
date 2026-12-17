using System;
using System.Collections.Generic;
using System.Linq;

namespace SAM.Game
{
    // What happens when a schedule is started while the queue is already on another one.
    public enum QueueMode
    {
        OneAtATime, // the new schedule waits in the queue
        Several,    // it runs alongside
        Ask,        // the user chooses each time
    }

    // The user's answer when QueueMode.Ask asks.
    public enum StartChoice
    {
        Queue,
        RunAlongside,
        Cancel,
    }

    public enum StartDecision
    {
        RunInQueue,   // run it as the queue's schedule
        RunAlongside, // run it outside the queue
        Queued,       // it waits in the queue
        Cancelled,
    }

    // One Steam account's schedule queue: which schedule the queue is on, and the schedules
    // waiting behind it, first to run first. Schedules run alongside are in neither.
    //
    // The queue is "held" while its schedule (Running) still has achievements to unlock, running
    // or paused: pausing it, or a Steam error, holds the queue until it is resumed. When that
    // schedule completes or is deleted, the first queued one takes its place.
    //
    // This class only keeps the order. Reading and writing schedule files, locking and starting
    // game windows are ScheduleControl's.
    public sealed class ScheduleQueueState
    {
        public QueueMode Mode { get; set; } = QueueMode.OneAtATime;

        // The game whose schedule the queue is on; 0 for none.
        public long Running { get; set; }

        public List<long> Queued { get; set; } = new();

        // The game's place in the queue, counting from 1; 0 when it isn't queued.
        public int PositionOf(long game) => this.Queued.IndexOf(game) + 1;

        // Decides what starting a game's schedule does. queueHeld says whether the queue's schedule
        // (Running) still has achievements to unlock. ask is only called when Mode is Ask and the
        // queue is held by another game.
        public StartDecision DecideStart(long game, bool queueHeld, Func<StartChoice> ask)
        {
            if (game == this.Running && queueHeld)
            {
                return StartDecision.RunInQueue; // resuming the queue's own schedule
            }

            if (this.Mode == QueueMode.Several)
            {
                this.Queued.Remove(game);
                return StartDecision.RunAlongside;
            }

            if (queueHeld == false)
            {
                this.Queued.Remove(game);
                this.Running = game;
                return StartDecision.RunInQueue;
            }

            if (this.Queued.Contains(game))
            {
                return StartDecision.Queued; // already waiting
            }

            var choice = this.Mode == QueueMode.Ask ? ask() : StartChoice.Queue;
            switch (choice)
            {
                case StartChoice.Queue:
                    this.Queued.Add(game);
                    return StartDecision.Queued;
                case StartChoice.RunAlongside:
                    return StartDecision.RunAlongside;
                default:
                    return StartDecision.Cancelled;
            }
        }

        // Asking is only needed when DecideStart would call ask.
        public bool WouldAsk(long game, bool queueHeld) =>
            this.Mode == QueueMode.Ask && queueHeld && game != this.Running && this.Queued.Contains(game) == false;

        // When the queue isn't held, moves it on to the first queued game that can still run
        // (canRun false drops it) and returns that game, which the caller starts. Returns 0 when
        // nothing should start.
        public long Advance(bool queueHeld, Func<long, bool> canRun)
        {
            if (queueHeld)
            {
                return 0;
            }

            this.Running = 0;
            while (this.Queued.Count > 0)
            {
                long next = this.Queued[0];
                this.Queued.RemoveAt(0);
                if (canRun(next))
                {
                    this.Running = next;
                    return next;
                }
            }
            return 0;
        }

        // Makes a queued (or any) game the queue's schedule straight away. The schedule the queue
        // was on goes back to the front of the queue, where it left off; it is returned so the
        // caller can pause it (0 when there was none).
        public long RunNow(long game, bool queueHeld)
        {
            long previous = queueHeld && this.Running != game ? this.Running : 0;
            this.Queued.Remove(game);
            if (previous != 0)
            {
                this.Queued.Remove(previous);
                this.Queued.Insert(0, previous);
            }
            this.Running = game;
            return previous;
        }

        public bool MoveUp(long game)
        {
            int index = this.Queued.IndexOf(game);
            if (index <= 0)
            {
                return false;
            }
            this.Queued.RemoveAt(index);
            this.Queued.Insert(index - 1, game);
            return true;
        }

        public bool MoveDown(long game)
        {
            int index = this.Queued.IndexOf(game);
            if (index < 0 || index == this.Queued.Count - 1)
            {
                return false;
            }
            this.Queued.RemoveAt(index);
            this.Queued.Insert(index + 1, game);
            return true;
        }

        // Takes a game out of the queue: it was paused while queued, deleted, or completed.
        public void Forget(long game)
        {
            this.Queued.Remove(game);
            if (this.Running == game)
            {
                this.Running = 0;
            }
        }

        // Empties the queue and returns what was in it, in order (switching to Several at once
        // starts them all alongside).
        public List<long> TakeQueued()
        {
            var taken = this.Queued.ToList();
            this.Queued.Clear();
            return taken;
        }

        // Drops duplicates, zeros and the running game from a file edited by hand or by an older build.
        public void Normalize()
        {
            this.Queued ??= new();
            this.Queued = this.Queued.Where(game => game > 0 && game != this.Running).Distinct().ToList();
            if (Enum.IsDefined(typeof(QueueMode), this.Mode) == false)
            {
                this.Mode = QueueMode.OneAtATime;
            }
        }
    }
}
