"use client";

import { useMutation } from "@tanstack/react-query";
import apiClient from "../lib/axios-client";
import type {
    GeminiRequest,
    GeminiResponse,
    KbFixBugRequest,
    KbFixBugResponse,
    KbSolverRequest,
    KbSolverResponse,
    ParsedFixBugAnalysis,
    KbFixBugItem,
    ParsedSolverAnalysis,
} from "../lib/ai-types";

function isKbFixBugItem(value: unknown): value is KbFixBugItem {
    if (typeof value !== "object" || value === null) return false;

    const item = value as Record<string, unknown>;
    return typeof item.message === "string" &&
        (item.line == null || typeof item.line === "number") &&
        (item.level == null || typeof item.level === "string") &&
        (item.fix == null || typeof item.fix === "string") &&
        (item.raw == null || typeof item.raw === "string");
}

export function useAnalyzeCode() {
    return useMutation({
        mutationFn: async (request: GeminiRequest) => {
            const { data } = await apiClient.post<GeminiResponse>(
                "/proxy/ai/gemini",
                request,
            );
            return data;
        },
    });
}

export function useKbFixBug() {
    return useMutation<ParsedFixBugAnalysis, Error, KbFixBugRequest>({
        mutationFn: async (request: KbFixBugRequest) => {
            const { data } = await apiClient.post<KbFixBugResponse>(
                "/proxy/ai/kb-fix-bug",
                request,
            );

            if (data.status !== "Success" && data.status !== "Error") {
                throw new Error("KB syntax analysis failed");
            }

            const parsedResult: unknown = JSON.parse(data.analysisResult);
            if (!Array.isArray(parsedResult) || !parsedResult.every(isKbFixBugItem)) {
                throw new Error("Invalid KB syntax analysis response");
            }

            return { ...data, analysisResult: parsedResult };
        },
        onError: (error) => {
            console.error("Lỗi khi gọi API FixBug:", error);
        },
    });
}

export function useKbSolver() {
    return useMutation<ParsedSolverAnalysis, Error, KbSolverRequest>({
        mutationFn: async (payload: KbSolverRequest) => {
            const { data } = await apiClient.post<KbSolverResponse>(
                "/proxy/ai/kb-solver",
                payload,
            );

            if (data.status !== "Success" && data.status !== "Error") {
                throw new Error("KB solver failed");
            }

            let steps: ParsedSolverAnalysis["steps"] = [];
            if (payload.type === 1 && data.status === "Success") {
                const parsed: unknown = JSON.parse(data.analysisResult);
                if (!Array.isArray(parsed) || !parsed.every(step => step && typeof step.id === "string" && typeof step.description === "string")) {
                    throw new Error("Invalid KB solver response");
                }
                steps = parsed;
            }

            return { ...data, type: payload.type, steps };
        },
        onError: (error) => {
            console.error("Solver API Error:", error);
        },
    });
}
