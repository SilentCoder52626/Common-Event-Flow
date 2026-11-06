/** Response of GET /api/v1/ping (backend PingEndpoint). */
export interface PingResponse {
    status: string;
    serverTimeUtc: string;
}
