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
builder.Services.AddSingleton<IMappingCache, InMemoryMappingCache>();
builder.Services.AddSingleton<MessageConverter>(sp => new MessageConverter(root, sp.GetRequiredService<IMappingCache>()));
builder.Services.AddSingleton<IMessageConverter>(sp => sp.GetRequiredService<MessageConverter>());

builder.Build().Run();
