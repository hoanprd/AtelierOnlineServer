using AOOfflineServer;

Console.OutputEncoding = System.Text.Encoding.UTF8;
var (app, _) = AoServerApp.Build(args);
app.Run();
