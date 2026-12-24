using HsumChaint.Shared;
using HsumChaint.Shared.CommonEnum;
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json.Serialization;

namespace HsumChaint.Domain.Features.User.DTOs
{
    public class InvitationDto
    {
        public int Id { get; set; }

        public int? MonasterySpaceId { get; set; }
        public string? MonasterySpaceName { get; set; }

        public int? InvitedUserId { get; set; }
        public string? InvitedUserName { get; set; }

        public int? InvitedById { get; set; }
        public string? InvitedByName { get; set; }

        public int SpaceRoleId { get; set; }
        public string? SpaceRoleName { get; set; }

        public InvitationStatus Status { get; set; }

        [JsonConverter(typeof(UtcNullableDateTimeJsonConverter))]
        public DateTime? CreatedAt { get; set; }
    }
}
