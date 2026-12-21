using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Ncpdp.Converter;
using Ncpdp.Converter.Api;
using Ncpdp.Converter.Mapping;

var builder = FunctionsApplication.CreateBuilder(args);

builder.ConfigureFunctionsWebApplication();

var root = RepositoryRoot.Find(Environment.GetEnvironmentVariable(RepositoryRoot.OverrideSetting), AppContext.BaseDirectory);
builder.Services.AddSingleton(new RepositoryRoot(root));
builder.Services.AddSingleton(RequestLimits.FromSetting(Environment.GetEnvironmentVariable(RequestLimits.Setting)));
builder.Services.AddSingleton<IMappingCache, InMemoryMappingCache>();
builder.Services.AddSingleton<MessageConverter>(sp => new MessageConverter(root, sp.GetRequiredService<IMappingCache>()));
builder.Services.AddSingleton<IMessageConverter>(sp => sp.GetRequiredService<MessageConverter>());
// The store shares the converter's loader, and so its IMappingCache (AD-3, AD-9).
builder.Services.AddSingleton(sp => new MappingStore(sp.GetRequiredService<MessageConverter>().Loader));

builder.Build().Run();
