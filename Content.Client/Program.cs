using Robust.Client;

namespace Content.Client
{
    internal static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            // Sunrise edit start - движок 289.0.13 с песочницей загружает Content.* второй раз, и клиент из исходников падает.
            // Лаунчер запускает клиент не отсюда, у игроков песочница остаётся. Убрать после обновления на движок с RobustToolbox#7373.
            // ContentStart.Start(args);
            ContentStart.StartLibrary(args, new GameControllerOptions { Sandboxing = false });
            // Sunrise edit end
        }
    }
}
