using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace XtremeIdiots.Portal.Repository.Api.Shared.OpenApi;

/// <summary>
/// Adds a Bearer JWT security scheme to the OpenAPI document.
/// </summary>
public class BearerSecuritySchemeTransformer(IAuthenticationSchemeProvider authenticationSchemeProvider) : IOpenApiDocumentTransformer
{
    public async Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        var authenticationSchemes = await authenticationSchemeProvider.GetAllSchemesAsync();

        if (authenticationSchemes.Any(authScheme => authScheme.Name == "Bearer"))
        {
            var requirements = new Dictionary<string, IOpenApiSecurityScheme>
            {
                ["Bearer"] = new OpenApiSecurityScheme
                {
                    Type = SecuritySchemeType.Http,
                    Scheme = "bearer",
                    BearerFormat = "JWT",
                    In = ParameterLocation.Header
                }
            };

            var components = document.Components ??= new OpenApiComponents();
            components.SecuritySchemes = requirements;

            if (document.Paths is not { } paths)
            {
                return;
            }

            foreach (var path in paths.Values)
            {
                if (path?.Operations is not { } operations)
                {
                    continue;
                }

                foreach (var operation in operations.Values)
                {
                    if (operation is null)
                    {
                        continue;
                    }

                    operation.Security ??= [];
                    operation.Security.Add(new OpenApiSecurityRequirement
                    {
                        [new OpenApiSecuritySchemeReference("Bearer", document)] = []
                    });
                }
            }
        }
    }
}
