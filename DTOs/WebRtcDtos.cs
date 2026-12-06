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

public record IceServerDto(string[] Urls, string? Username = null, string? Credential = null);

public record UserPresenceDto(int UserId, bool IsOnline);