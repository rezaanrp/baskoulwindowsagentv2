using Application.Tools;
using Infra.Data.Context;
using Infra.Data.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace WebUI.Common.Configuration
{
    public static class WebApplicationExtensions
    {
        public static async Task MigrateAndSeedDatabaseAsync(this WebApplication app)
        {
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<WriteDbContext>();

            await db.Database.MigrateAsync();
            await ApplicationStartupSeeder.SeedAsync(scope.ServiceProvider);
        }

        public static WebApplication UseWebUiPipeline(this WebApplication app)
        {
            if (app.Environment.IsProduction())
            {
                app.UseHsts();
            }

            app.UseStatusCodePages(context =>
            {
                var response = context.HttpContext.Response;
                if (response.StatusCode == 404)
                {
                    response.Redirect("/Error/NotFound");
                }
                else if (response.StatusCode == 500)
                {
                    response.Redirect("/Error/ServerError");
                }

                return Task.CompletedTask;
            });

            app.UseDynamicAppName();
            app.UseStaticFiles();
            app.UseCors("AllowAll");
            app.UseRouting();
            app.UseAuthentication();
            app.UseAuthorization();

            app.MapHub<ReceiveWeightFromScale>("/{appName}/hubs/weight");
            app.MapHub<ReceiveWeightFromScale>("/hubs/weight");

            app.MapControllerRoute(
                name: "default",
                pattern: "{controller=Home}/{action=Index}/{id?}");

            app.MapControllerRoute(
                name: "areas",
                pattern: "{area:exists}/{controller=Home}/{action=Index}/{id?}");

            app.MapRazorPages();

            return app;
        }

        private static IApplicationBuilder UseDynamicAppName(this IApplicationBuilder app)
        {
            var actions = app.ApplicationServices.GetRequiredService<IActionDescriptorCollectionProvider>();
            var nonTenantRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "api", "Identity", "hubs", "Error"
            };
            foreach (var action in actions.ActionDescriptors.Items.OfType<ControllerActionDescriptor>())
            {
                nonTenantRoots.Add(action.ControllerName);
                if (action.RouteValues.TryGetValue("area", out var area) && !string.IsNullOrEmpty(area))
                    nonTenantRoots.Add(area);
            }
            var webRoot = app.ApplicationServices.GetRequiredService<IWebHostEnvironment>().WebRootPath;
            if (Directory.Exists(webRoot))
                foreach (var directory in Directory.GetDirectories(webRoot))
                    nonTenantRoots.Add(Path.GetFileName(directory));

            return app.Use(async (context, next) =>
            {
                var path = context.Request.Path.Value;

                if (!string.IsNullOrEmpty(path))
                {
                    var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
                    if (segments.Length > 0 && !segments[0].Contains('.') && !nonTenantRoots.Contains(segments[0]))
                    {
                        var originalPath = context.Request.Path;
                        var originalPathBase = context.Request.PathBase;
                        context.Items["OriginalRequestPath"] = $"{originalPathBase}{originalPath}{context.Request.QueryString}";
                        context.Items["AppName"] = segments[0];
                        context.Request.Path = "/" + string.Join('/', segments.Skip(1));
                        context.Request.PathBase = originalPathBase.Add(new PathString("/" + segments[0]));
                        try
                        {
                            await next();
                        }
                        finally
                        {
                            context.Request.Path = originalPath;
                            context.Request.PathBase = originalPathBase;
                        }
                        return;
                    }
                }

                await next();
            });
        }
    }
}
