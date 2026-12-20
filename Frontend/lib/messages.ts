import { isAxiosError } from "axios";

import i18n from "../src/i18n";

const ERROR_CODE_KEYS = {
    "AUTH.USERNAME_EXISTS": "errors.codes.AUTH_USERNAME_EXISTS",
    "AUTH.EMAIL_EXISTS": "errors.codes.AUTH_EMAIL_EXISTS",
    "AUTH.INVALID_CREDENTIALS": "errors.codes.AUTH_INVALID_CREDENTIALS",
    "AUTH.INVALID_REFRESH_TOKEN": "errors.codes.AUTH_INVALID_REFRESH_TOKEN",
    "AUTH.USER_NOT_FOUND": "errors.codes.AUTH_USER_NOT_FOUND",
    "AUTH.UNAUTHORIZED": "errors.codes.AUTH_UNAUTHORIZED",
    "CHECKLIST.NOT_FOUND": "errors.codes.CHECKLIST_NOT_FOUND",
    "CHECKLIST.FORBIDDEN": "errors.codes.CHECKLIST_FORBIDDEN",
    "CHECKLIST.DUPLICATE_PROBLEM": "errors.codes.CHECKLIST_DUPLICATE_PROBLEM",
    "HISTORY.NOT_FOUND": "errors.codes.HISTORY_NOT_FOUND",
    "HISTORY.FORBIDDEN": "errors.codes.HISTORY_FORBIDDEN",
    "AI.UNAVAILABLE": "errors.codes.AI_UNAVAILABLE",
    "AI.INVALID_REQUEST": "errors.codes.AI_INVALID_REQUEST",
    "RATE_LIMIT.EXCEEDED": "errors.codes.RATE_LIMIT_EXCEEDED",
    "RATE_LIMIT.LLM_EXCEEDED": "errors.codes.RATE_LIMIT_LLM_EXCEEDED",
} as const;

export type ErrorCode = keyof typeof ERROR_CODE_KEYS;

export const ERROR_CODES: Readonly<Record<ErrorCode, string>> = {
    get "AUTH.USERNAME_EXISTS"() {
        return i18n.t(ERROR_CODE_KEYS["AUTH.USERNAME_EXISTS"]);
    },
    get "AUTH.EMAIL_EXISTS"() {
        return i18n.t(ERROR_CODE_KEYS["AUTH.EMAIL_EXISTS"]);
    },
    get "AUTH.INVALID_CREDENTIALS"() {
        return i18n.t(ERROR_CODE_KEYS["AUTH.INVALID_CREDENTIALS"]);
    },
    get "AUTH.INVALID_REFRESH_TOKEN"() {
        return i18n.t(ERROR_CODE_KEYS["AUTH.INVALID_REFRESH_TOKEN"]);
    },
    get "AUTH.USER_NOT_FOUND"() {
        return i18n.t(ERROR_CODE_KEYS["AUTH.USER_NOT_FOUND"]);
    },
    get "AUTH.UNAUTHORIZED"() {
        return i18n.t(ERROR_CODE_KEYS["AUTH.UNAUTHORIZED"]);
    },
    get "CHECKLIST.NOT_FOUND"() {
        return i18n.t(ERROR_CODE_KEYS["CHECKLIST.NOT_FOUND"]);
    },
    get "CHECKLIST.FORBIDDEN"() {
        return i18n.t(ERROR_CODE_KEYS["CHECKLIST.FORBIDDEN"]);
    },
    get "CHECKLIST.DUPLICATE_PROBLEM"() {
        return i18n.t(ERROR_CODE_KEYS["CHECKLIST.DUPLICATE_PROBLEM"]);
    },
    get "HISTORY.NOT_FOUND"() {
        return i18n.t(ERROR_CODE_KEYS["HISTORY.NOT_FOUND"]);
    },
    get "HISTORY.FORBIDDEN"() {
        return i18n.t(ERROR_CODE_KEYS["HISTORY.FORBIDDEN"]);
    },
    get "AI.UNAVAILABLE"() {
        return i18n.t(ERROR_CODE_KEYS["AI.UNAVAILABLE"]);
    },
    get "AI.INVALID_REQUEST"() {
        return i18n.t(ERROR_CODE_KEYS["AI.INVALID_REQUEST"]);
    },
    get "RATE_LIMIT.EXCEEDED"() {
        return i18n.t(ERROR_CODE_KEYS["RATE_LIMIT.EXCEEDED"]);
    },
    get "RATE_LIMIT.LLM_EXCEEDED"() {
        return i18n.t(ERROR_CODE_KEYS["RATE_LIMIT.LLM_EXCEEDED"]);
    },
};

export const MESSAGES = {
    auth: {
        get loginSuccess() {
            return i18n.t("auth.messages.loginSuccess");
        },
        get registerSuccess() {
            return i18n.t("auth.messages.registerSuccess");
        },
        get logoutSuccess() {
            return i18n.t("auth.messages.logoutSuccess");
        },
        get sessionExpired() {
            return i18n.t("auth.messages.sessionExpired");
        },
        get loginFailed() {
            return i18n.t("auth.messages.loginFailed");
        },
        get registerFailed() {
            return i18n.t("auth.messages.registerFailed");
        },
        get invalidCredentials() {
            return i18n.t("auth.messages.invalidCredentials");
        },
        get accountExists() {
            return i18n.t("auth.messages.accountExists");
        },
    },
    validation: {
        get usernameOrEmailRequired() {
            return i18n.t("auth.validation.usernameOrEmailRequired");
        },
        get usernameRequired() {
            return i18n.t("auth.validation.usernameRequired");
        },
        get usernameLength() {
            return i18n.t("auth.validation.usernameLength");
        },
        get emailInvalid() {
            return i18n.t("auth.validation.emailInvalid");
        },
        get passwordMinLength() {
            return i18n.t("auth.validation.passwordMinLength");
        },
        get passwordMismatch() {
            return i18n.t("auth.validation.passwordMismatch");
        },
    },
    network: {
        get connectionError() {
            return i18n.t("errors.network.connectionError");
        },
        get serverError() {
            return i18n.t("errors.network.serverError");
        },
        get unknownError() {
            return i18n.t("errors.network.unknownError");
        },
    },
} as const;

interface ApiErrorPayload {
    code?: string;
    message?: string;
    error?: string;
    title?: string;
    retryAfterSeconds?: number;
}

function isErrorCode(value: string): value is ErrorCode {
    return Object.prototype.hasOwnProperty.call(ERROR_CODE_KEYS, value);
}

export function isAiApiPath(url = ""): boolean {
    return url.includes("/ai/") || url.includes("/metadata/");
}

function getRetryAfterSeconds(error: unknown): number | undefined {
    if (!isAxiosError<ApiErrorPayload>(error) || error.response?.status !== 429) {
        return undefined;
    }

    const bodySeconds = error.response.data?.retryAfterSeconds;
    const header = error.response.headers["retry-after"];
    const seconds = bodySeconds ?? (typeof header === "string" || typeof header === "number" ? Number(header) : NaN);
    if (Number.isFinite(seconds) && seconds > 0) {
        return Math.ceil(seconds);
    }

    const retryDate = typeof header === "string" ? Date.parse(header) : NaN;
    return Number.isFinite(retryDate)
        ? Math.max(1, Math.ceil((retryDate - Date.now()) / 1000))
        : undefined;
}

export function resolveApiErrorMessage(
    error: unknown,
    fallback: string = MESSAGES.network.unknownError
): string {
    if (isAxiosError(error)) {
        const data = error.response?.data as ApiErrorPayload | undefined;
        const status = error.response?.status;
        const url = error.config?.url ?? "";
        const isAiPath = isAiApiPath(url);

        if (status === 429) {
            const message = data?.code === "RATE_LIMIT.LLM_EXCEEDED"
                ? ERROR_CODES["RATE_LIMIT.LLM_EXCEEDED"]
                : ERROR_CODES["RATE_LIMIT.EXCEEDED"];
            const retryAfter = getRetryAfterSeconds(error);
            return retryAfter === undefined
                ? message
                : `${message} ${i18n.t("errors.retryAfter", { seconds: retryAfter })}`;
        }
        if (data?.code && isErrorCode(data.code)) {
            return i18n.t(ERROR_CODE_KEYS[data.code]);
        }
        if (status === 503) {
            return isAiPath
                ? ERROR_CODES["AI.UNAVAILABLE"]
                : MESSAGES.network.serverError;
        }
        if (data?.message) {
            return isErrorCode(data.message)
                ? i18n.t(ERROR_CODE_KEYS[data.message])
                : data.message;
        }
        if (data?.error) {
            return data.error;
        }
        if (data?.title) {
            return data.title;
        }

        if (status === 401) {
            return MESSAGES.auth.invalidCredentials;
        }
        if (status === 409) {
            return MESSAGES.auth.accountExists;
        }
        if (status && status >= 500) {
            return isAiPath
                ? ERROR_CODES["AI.UNAVAILABLE"]
                : MESSAGES.network.serverError;
        }
        if (!error.response) {
            return MESSAGES.network.connectionError;
        }
    }

    return fallback;
}
