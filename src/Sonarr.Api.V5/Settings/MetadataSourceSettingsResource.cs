using NzbDrone.Core.Configuration;
using Sonarr.Http.REST;

namespace Sonarr.Api.V5.Settings;

public class MetadataSourceSettingsResource : RestResource
{
    public const string PrivateValue = "********";

    public int PreferredMetadataLanguage { get; set; }
    public bool AniDbEnabled { get; set; }
    public bool AniDbAlwaysSearch { get; set; }
    public bool AniDbOnly { get; set; }
    public string? AniDbClientName { get; set; }
    public int AniDbClientVersion { get; set; }
    public string? AniDbUsername { get; set; }
    public string? AniDbPassword { get; set; }
}

public static class MetadataSourceSettingsResourceMapper
{
    public static MetadataSourceSettingsResource ToResource(IConfigService model)
    {
        return new MetadataSourceSettingsResource
        {
            PreferredMetadataLanguage = model.PreferredMetadataLanguage,
            AniDbEnabled = model.AniDbEnabled,
            AniDbAlwaysSearch = model.AniDbAlwaysSearch,
            AniDbOnly = model.AniDbOnly,
            AniDbClientName = model.AniDbClientName,
            AniDbClientVersion = model.AniDbClientVersion,
            AniDbUsername = model.AniDbUsername,
            AniDbPassword = string.IsNullOrEmpty(model.AniDbPassword) ? string.Empty : MetadataSourceSettingsResource.PrivateValue
        };
    }
}
