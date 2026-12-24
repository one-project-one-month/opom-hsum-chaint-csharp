using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json.Serialization;
using HsumChaint.Shared;

namespace HsumChaint.Domain.Features.Auth.DTOs
{
    public class GenerateRefreshTokenDto
    {

        public int? UserId { get; set; }

        public string? RefreshToken { get; set; }

        [JsonConverter(typeof(UtcNullableDateTimeJsonConverter))]
        public DateTime? ExpiresAt { get; set; }

    }
}




