using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Languages;
using Sonarr.Http;

namespace Sonarr.Api.V5.Settings;

[V5ApiController("settings/metadata")]
public class MetadataSourceSettingsController : SettingsController<MetadataSourceSettingsResource>
{
    private readonly IConfigService _configService;

    public MetadataSourceSettingsController(IConfigFileProvider configFileProvider, IConfigService configService)
        : base(configFileProvider, configService)
    {
        _configService = configService;

        SharedValidator.RuleFor(c => c.PreferredMetadataLanguage).Custom((value, context) =>
        {
            if (!Language.All.Any(o => o.Id == value))
            {
                context.AddFailure("Invalid Metadata Language value");
            }
        });

        SharedValidator.RuleFor(c => c.PreferredMetadataLanguage)
                       .GreaterThanOrEqualTo(1)
                       .WithMessage("The Metadata Language value cannot be less than 1");

        SharedValidator.RuleFor(c => c.AniDbClientName)
                       .NotEmpty()
                       .When(c => c.AniDbEnabled)
                       .WithMessage("An AniDB client name is required, register one at anidb.net");

        SharedValidator.RuleFor(c => c.AniDbClientName)
                       .Matches("^[A-Za-z0-9]*$")
                       .WithMessage("AniDB client names only contain letters and numbers");

        SharedValidator.RuleFor(c => c.AniDbClientVersion)
                       .GreaterThanOrEqualTo(1)
                       .When(c => c.AniDbEnabled);
    }

    public override Results<Accepted<MetadataSourceSettingsResource>, NotFound> SaveSettings(MetadataSourceSettingsResource resource)
    {
        // The stored password is never sent to the UI, keep it unless a new one was entered
        if (resource.AniDbPassword == MetadataSourceSettingsResource.PrivateValue)
        {
            resource.AniDbPassword = _configService.AniDbPassword;
        }

        resource.AniDbClientName ??= string.Empty;
        resource.AniDbUsername ??= string.Empty;
        resource.AniDbPassword ??= string.Empty;

        return base.SaveSettings(resource);
    }

    protected override MetadataSourceSettingsResource ToResource(IConfigFileProvider configFile, IConfigService model)
    {
        return MetadataSourceSettingsResourceMapper.ToResource(model);
    }
}
