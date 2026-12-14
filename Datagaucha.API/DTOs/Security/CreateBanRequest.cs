/* Copyright (c) 2026 DohCode
    This code is licensed under the MIT License (see LICENSE file for details) */

public class CreateBanRequest
{
    public long userId { get; set; }
    public string reason { get; set; } = "";
    public DateTime bannedAt { get; set; }
    public DateTime? expiresAt { get; set; }
}
