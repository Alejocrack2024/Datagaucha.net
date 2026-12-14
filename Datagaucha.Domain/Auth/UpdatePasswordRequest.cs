/* Copyright (c) 2026 DohCode
    This code is licensed under the MIT License (see LICENSE file for details) */
    
namespace Datagaucha.Domain.Auth;

public class UpdatePasswordRequest
{
    public string currentPassword { get; set; } = string.Empty;

    public string newPassword { get; set; } = string.Empty;
}
