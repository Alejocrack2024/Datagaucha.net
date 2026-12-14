/* Copyright (c) 2026 DohCode
    This code is licensed under the MIT License (see LICENSE file for details) */

namespace Datagaucha.API.DTOs.Auth;

public class PublicUserProfileResponse
{
    public long id { get; set; }
    public string name { get; set; } = string.Empty;
    public string userName { get; set; } = string.Empty;
    public string? avatarUrl { get; set; }
}
