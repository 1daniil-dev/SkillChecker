using System.Runtime.CompilerServices;
using SkillChecker.Common.Protocol;

[assembly: InternalsVisibleTo("SkillChecker.Tests")]
[assembly: InternalsVisibleTo("SkillChecker.Desktop.Tests")]

namespace SkillCheckerServer
{
    public partial class Server
    {
        internal bool SeparateReview { get; set; }
        private sealed record ReviewGrant(Guid Session, Guid? Run, DateTimeOffset Until);
        private readonly Dictionary<Guid, ReviewGrant> _grants = new();

        private ProtocolMessage Review(ProtocolMessage request, long connection, Guid session)
        {
            var id = request.Body<Guid>();
            Grade grade;
            lock (_stateLock)
            {
                if (Monitor.Find(connection, session) == null || !_grants.TryGetValue(id, out var grant) ||
                    grant.Session != session || !ReviewAllowed(grant))
                    return request.Error("Разбор недоступен.");

                var result = Works.Find(id);
                if (result == null || result.RunId != grant.Run)
                    return request.Error("Работа удалена преподавателем.");
                grade = GradeFor(result);
            }
            return request.Reply(Commands.Review, grade);
        }

        private bool ReviewAllowed(ReviewGrant grant)
        {
            if (grant.Run.HasValue && grant.Run == _run?.Id) return _run!.CanReview;
            return DateTimeOffset.UtcNow < grant.Until;
        }

        private void ExpireGrants(DateTimeOffset now)
        {
            foreach (var item in _grants)
                if (item.Value.Until <= now && (item.Value.Run == null || item.Value.Run != _run?.Id))
                    _grants.Remove(item.Key);
        }
    }
}
