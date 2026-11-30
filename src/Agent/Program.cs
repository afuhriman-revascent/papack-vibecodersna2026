using PaPack.Agent;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddHostedService<PdfPrinter>();
builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();
