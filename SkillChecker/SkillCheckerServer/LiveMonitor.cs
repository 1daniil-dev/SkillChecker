using SkillChecker.Common.Protocol;

namespace SkillCheckerServer
{
    public sealed record LiveStudent(StudentProgress Progress, bool Connected, bool Completed);

    public sealed class LiveMonitor
    {
        private sealed record Entry(StudentProgress Progress, long Owner, long Seen, bool Completed);

        private readonly Dictionary<Guid, Entry> _students = new();
        private long _sequence;

        internal long NewConnection() => Interlocked.Increment(ref _sequence);

        internal bool Update(long connection, StudentProgress progress)
        {
            if (!progress.IsValid()) return false;
            lock (_students)
            {
                if (_students.TryGetValue(progress.SessionId, out var previous))
                {
                    if (Math.Abs(previous.Owner) > connection ||
                        previous.Progress.StudentName != progress.StudentName || previous.Progress.Group != progress.Group)
                        return false;
                }
                if (previous?.Completed == true)
                {
                    _students[progress.SessionId] = previous with { Owner = connection, Seen = Environment.TickCount64 };
                    return true;
                }
                _students[progress.SessionId] = new Entry(progress, connection, Environment.TickCount64, false);
                return true;
            }
        }

        internal bool IsOnline(Guid id)
        {
            lock (_students)
                return _students.TryGetValue(id, out var item) && item.Owner > 0 &&
                    !item.Completed && Environment.TickCount64 - item.Seen < 12000;
        }

        internal StudentProgress? Find(long connection, Guid id)
        {
            lock (_students)
                return _students.TryGetValue(id, out var item) && item.Owner == connection ? item.Progress : null;
        }

        internal void Complete(long connection, Guid id, string test, int answered, int total)
        {
            lock (_students)
            {
                if (!_students.TryGetValue(id, out var item) || item.Owner != connection) return;
                var final = item.Progress with { TestName = test, Answered = answered, Total = total, SecondsLeft = null };
                _students[id] = item with { Progress = final, Completed = true, Seen = Environment.TickCount64 };
            }
        }

        internal void Disconnect(long connection, Guid id)
        {
            lock (_students)
            {
                if (_students.TryGetValue(id, out var item) && item.Owner == connection)
                    _students[id] = item with { Owner = -connection };
            }
        }

        public List<LiveStudent> Snapshot()
        {
            lock (_students)
            {
                long now = Environment.TickCount64;
                var rows = new List<LiveStudent>();
                foreach (var item in _students.Values)
                {
                    long elapsed = (now - item.Seen) / 1000;
                    var progress = item.Progress;
                    if (elapsed >= 7200)
                    {
                        _students.Remove(progress.SessionId);
                        continue;
                    }
                    if (progress.SecondsLeft is int seconds)
                        progress = progress with { SecondsLeft = Math.Max(0, seconds - (int)elapsed) };
                    rows.Add(new LiveStudent(progress, !item.Completed && item.Owner > 0 && elapsed < 12, item.Completed));
                }
                return rows;
            }
        }
    }
}
