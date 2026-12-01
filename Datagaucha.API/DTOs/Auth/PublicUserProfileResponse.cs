namespace Datagaucha.API.DTOs.Auth;

public class PublicUserProfileResponse
{
    public long id { get; set; }
    public string name { get; set; } = string.Empty;
    public string userName { get; set; } = string.Empty;
    public string? avatarUrl { get; set; }
}
