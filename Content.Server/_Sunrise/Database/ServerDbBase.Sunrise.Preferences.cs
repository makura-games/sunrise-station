using System.Linq;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

// ReSharper disable once CheckNamespace
namespace Content.Server.Database;

public abstract partial class ServerDbBase
{
    private static void StoreSunriseProfileData(Profile profile, HumanoidCharacterProfile humanoid)
    {
        profile.TtsVoice = humanoid.TtsVoice;
        profile.BodyType = humanoid.BodyType;
        profile.Width = humanoid.Width;
        profile.Height = humanoid.Height;

        profile.JobAlternativeTitles.Clear();
        profile.JobAlternativeTitles.AddRange(
            humanoid.JobAlternativeTitles.Select(job => new JobAlternativeTitle
            {
                JobName = job.Key,
                Title = job.Value.Id,
            }));

        profile.ScenarioJobs.Clear();
        foreach (var (scenario, priorities) in humanoid.SunriseProfile.ScenarioJobPriorities)
        {
            profile.ScenarioJobs.AddRange(
                priorities
                    .Where(job => job.Value != JobPriority.Never)
                    .Select(job => new ScenarioJob
                    {
                        Scenario = scenario,
                        JobName = job.Key,
                        Priority = (DbJobPriority) job.Value,
                    }));
        }
    }
}
