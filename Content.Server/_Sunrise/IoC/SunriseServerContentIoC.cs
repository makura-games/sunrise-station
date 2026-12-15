#if SUNRISE_PRIVATE
using Content.Server._SunrisePrivate.JoinQueue;
using Content.Server._SunrisePrivate.MakuraAuth;
using Content.Server._SunrisePrivate.Sponsors;
using Content.Server._SunrisePrivate.AntiNuke;
using Content.Server._SunrisePrivate.IPBlocking;
using Content.Shared.Connection.IPBlocking;
using Content.Sunrise.Interfaces.Server;
using Content.Sunrise.Interfaces.Shared;
using SunrisePrivate.Content.Server.Ani;
#endif

namespace Content.Server._Sunrise.IoC;

internal static class SunriseServerContentIoC
{
    public static void Register()
    {
#if SUNRISE_PRIVATE
        IoCManager.Register<ISharedAccountBindingsManager, ServerAccountBindingsManager>();
        IoCManager.Register<ISharedSponsorsManager, ServerSponsorsManager>();
        IoCManager.Register<ISponsorInventoryManager, ServerSponsorsManager>();
        IoCManager.Register<IServerSponsorInventoryManager, ServerSponsorsManager>();
        IoCManager.Register<IServerJoinQueueManager, JoinQueueManager>();
        IoCManager.Register<AntiNukeManager>();
        IoCManager.Register<ITrustedProxyService, TrustedProxyService>();
        IoCManager.Register<IIPBlockingSystem, IPBlockingSystem>();
#endif
    }
}
