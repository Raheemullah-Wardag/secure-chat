namespace SecureChat.Api.DTOs;

public record FileTransferInitResult(
    bool Accepted,
    Guid? TransferId,
    bool PeerOnline,
    string? Reason = null
);

public record WebRtcOfferPayload(
    Guid ConversationId,
    int SenderId,
    Guid TransferId,
    string SdpOffer
);

public record WebRtcAnswerPayload(
    Guid ConversationId,
    int SenderId,
    Guid TransferId,
    string SdpAnswer
);

public record WebRtcIceCandidatePayload(
    Guid ConversationId,
    int SenderId,
    Guid TransferId,
    string CandidateJson
);

public class IceServerDto
{
    public string[] Urls { get; set; } = Array.Empty<string>();
    public string? Username { get; set; }
    public string? Credential { get; set; }
}

public record UserPresenceDto(int UserId, bool IsOnline);