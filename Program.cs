using TradeFileProcessor;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddWindowsService(options =>
{
    options.ServiceName = "Trade File Processor Service"; // Tên hiển thị trong services.msc
});

builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();
