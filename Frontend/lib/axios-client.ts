import axios, {
    type AxiosError,
    type InternalAxiosRequestConfig,
} from "axios";
import { toast } from "sonner";
import {
    clearAuthStorage,
    dispatchAuthLogout,
    getAccessToken,
    getRefreshToken,
    setAuthSession,
    type AuthResponse,
} from "./auth-storage";
import { isAiApiPath, MESSAGES, resolveApiErrorMessage } from "./messages";

const API_BASE_URL = import.meta.env.VITE_API_BASE_URL;

if (!API_BASE_URL) {
    throw new Error("Missing required environment variable: VITE_API_BASE_URL");
}

const NORMALIZED_BASE_URL = API_BASE_URL.replace(/\/+$/, "");

const AUTH_SKIP_REFRESH_PATHS = [
    "/auth/login",
    "/auth/register",
    "/auth/refresh",
    "/auth/logout",
    "/admin/diagnostics",
];

interface RetryableRequestConfig extends InternalAxiosRequestConfig {
    _retry?: boolean;
}

const apiClient = axios.create({
    baseURL: API_BASE_URL,
    headers: {
        "Content-Type": "application/json",
    },
});

apiClient.interceptors.request.use((config) => {
    const token = getAccessToken();
    if (token) {
        config.headers.Authorization = `Bearer ${token}`;
    }
    return config;
});

let refreshPromise: Promise<AuthResponse> | null = null;

function shouldSkipRefresh(url?: string): boolean {
    if (!url) return false;
    return AUTH_SKIP_REFRESH_PATHS.some((path) => url.includes(path));
}

function handleSessionExpired(): void {
    clearAuthStorage();
    dispatchAuthLogout();
    toast.error(MESSAGES.auth.sessionExpired);
}

function notifyRequestError(error: unknown, url = ""): void {
    const handledLocally = isAiApiPath(url) ||
        url.includes("/admin/diagnostics") ||
        url.includes("/auth/login") ||
        url.includes("/auth/register") ||
        url.includes("/auth/me");
    if (handledLocally || !axios.isAxiosError(error)) return;

    const status = error.response?.status;
    if (status === 429) {
        toast.error(resolveApiErrorMessage(error));
    } else if (!error.response) {
        toast.error(MESSAGES.network.connectionError);
    } else if (status && status >= 500) {
        toast.error(MESSAGES.network.serverError);
    }
}

async function refreshAccessToken(refreshToken: string): Promise<AuthResponse> {
    const response = await axios.post<AuthResponse>(
        `${NORMALIZED_BASE_URL}/auth/refresh`,
        { refreshToken },
        {
            headers: {
                "Content-Type": "application/json",
            },
        }
    );

    if (getRefreshToken() !== refreshToken) {
        throw new Error("Session changed during token refresh");
    }
    setAuthSession(response.data);
    return response.data;
}

apiClient.interceptors.response.use(
    (response) => response,
    async (error: AxiosError) => {
        const originalRequest = error.config as
            | RetryableRequestConfig
            | undefined;
        const status = error.response?.status;

        if (
            status === 401 &&
            originalRequest &&
            !originalRequest._retry &&
            !shouldSkipRefresh(originalRequest.url)
        ) {
            originalRequest._retry = true;

            if (!refreshPromise) {
                const refreshToken = getRefreshToken();
                if (!refreshToken) {
                    handleSessionExpired();
                    return Promise.reject(error);
                }

                refreshPromise = refreshAccessToken(refreshToken)
                    .catch((refreshError) => {
                        const refreshStatus = axios.isAxiosError(refreshError)
                            ? refreshError.response?.status : undefined;
                        if (getRefreshToken() === refreshToken &&
                            (refreshStatus === 400 || refreshStatus === 401 || refreshStatus === 403)) {
                            handleSessionExpired();
                        }
                        throw refreshError;
                    })
                    .finally(() => {
                        refreshPromise = null;
                    });
            }

            try {
                const authData = await refreshPromise;
                originalRequest.headers.Authorization = `Bearer ${authData.accessToken}`;
                return apiClient(originalRequest);
            } catch (refreshError) {
                notifyRequestError(refreshError, originalRequest.url);
                return Promise.reject(refreshError);
            }
        }

        notifyRequestError(error, originalRequest?.url);
        return Promise.reject(error);
    }
);

export default apiClient;
