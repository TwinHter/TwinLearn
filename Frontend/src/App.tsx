"use client";

import { lazy, Suspense, useState } from "react";
import { useTranslation } from "react-i18next";
import {
    Navigate,
    Outlet,
    Route,
    Routes,
    useLocation,
    useNavigate,
} from "react-router-dom";
import { BookOpen, Loader2 } from "lucide-react";
import Navigation from "../components/navigation";
import Navbar from "../components/navbar";
import { PageContainer, StateMessage } from "../components/common";
import { useAuth } from "../contexts/auth-context";

const ChecklistPage = lazy(() => import("../components/checklist-page"));
const ProblemsPage = lazy(() => import("../components/problems-page"));
const AiHelperPage = lazy(() => import("../components/ai-helper-page"));
const IntroductionPage = lazy(() => import("../components/introduction-page"));
const AdminDiagnosticsPage = lazy(
    () => import("../components/admin-diagnostics-page")
);
const AuthPage = lazy(() => import("../components/auth-page"));
const LandingPage = lazy(() => import("../components/landing-page"));

interface LocationState {
    from?: string;
}

function PageLoadingFallback({ fullScreen = false }: { fullScreen?: boolean }) {
    const { t } = useTranslation();

    return (
        <div
            role="status"
            className={
                fullScreen
                    ? "flex min-h-screen items-center justify-center bg-background px-4 text-foreground"
                    : "flex min-h-[50vh] items-center justify-center px-4 text-foreground"
            }
        >
            <div className="flex items-center gap-2.5 rounded-xl border border-border bg-card px-5 py-3.5 text-sm font-medium text-muted-foreground shadow-sm">
                <Loader2
                    className="h-4 w-4 animate-spin text-primary"
                    aria-hidden="true"
                />
                <span>{t("common.loadingPage")}</span>
            </div>
        </div>
    );
}

function NotFoundPage() {
    const { t } = useTranslation();
    const navigate = useNavigate();

    return (
        <PageContainer className="py-10">
            <StateMessage
                variant="empty"
                title={t("common.notFoundTitle")}
                description={t("common.notFoundDesc")}
                actionLabel={t("common.backToHome")}
                onAction={() => navigate("/intro")}
            />
        </PageContainer>
    );
}

function AuthenticatedLayout() {
    const [isSidebarOpen, setIsSidebarOpen] = useState<boolean>(true);
    const [isMobileMenuOpen, setIsMobileMenuOpen] = useState<boolean>(false);

    return (
        <div className="flex h-screen overflow-hidden bg-background text-foreground">
            <Navigation
                isSidebarOpen={isSidebarOpen}
                isMobileMenuOpen={isMobileMenuOpen}
                onCloseMobileMenu={() => setIsMobileMenuOpen(false)}
            />

            <div className="flex min-w-0 flex-1 flex-col overflow-hidden">
                <Navbar
                    sidebarOpen={isSidebarOpen}
                    onToggleSidebar={() => setIsSidebarOpen((prev) => !prev)}
                    onOpenMobileMenu={() => setIsMobileMenuOpen(true)}
                />

                <main className="flex-1 overflow-y-auto px-4 py-6 sm:px-6 lg:px-8">
                    <Suspense fallback={<PageLoadingFallback />}>
                        <Outlet />
                    </Suspense>
                </main>
            </div>
        </div>
    );
}

function resolvePostAuthRedirect(state: unknown): string {
    const from = (state as LocationState | null)?.from;
    if (
        typeof from === "string" &&
        from.startsWith("/") &&
        !from.startsWith("//") &&
        from !== "/" &&
        from !== "/login" &&
        from !== "/register"
    ) {
        return from;
    }
    return "/intro";
}

export default function App() {
    const { t } = useTranslation();
    const { isAuthenticated, isLoading, sessionError, retrySession, user } = useAuth();
    const location = useLocation();
    const isAdmin = user?.role === "Admin";

    if (isLoading) {
        return (
            <main className="flex min-h-screen items-center justify-center bg-background px-4 text-foreground">
                <div
                    role="status"
                    className="flex flex-col items-center gap-4 rounded-2xl border border-border bg-card px-8 py-7 text-center shadow-sm"
                >
                    <div className="flex h-12 w-12 items-center justify-center rounded-xl bg-gradient-to-br from-primary to-brand-accent text-primary-foreground shadow-sm">
                        <BookOpen className="h-6 w-6" aria-hidden="true" />
                    </div>
                    <div className="flex items-center gap-2.5 text-muted-foreground">
                        <Loader2
                            className="h-4 w-4 animate-spin text-primary"
                            aria-hidden="true"
                        />
                        <p className="text-sm font-medium text-foreground">
                            {t("auth.loadingSession")}
                        </p>
                    </div>
                </div>
            </main>
        );
    }

    if (sessionError) {
        return (
            <main className="flex min-h-screen items-center justify-center bg-background px-4">
                <StateMessage
                    variant="error"
                    title={t("auth.sessionCheckError")}
                    description={sessionError}
                    actionLabel={t("common.retry")}
                    onAction={retrySession}
                />
            </main>
        );
    }

    if (!isAuthenticated) {
        const loginRedirect = (
            <Navigate
                to="/login"
                state={{ from: location.pathname + location.search }}
                replace
            />
        );

        return (
            <Suspense fallback={<PageLoadingFallback fullScreen />}>
                <Routes>
                    <Route path="/" element={<LandingPage />} />
                    <Route
                        path="/login"
                        element={<AuthPage key="login" initialMode="login" />}
                    />
                    <Route
                        path="/register"
                        element={
                            <AuthPage key="register" initialMode="register" />
                        }
                    />
                    <Route path="/intro" element={loginRedirect} />
                    <Route path="/problems" element={loginRedirect} />
                    <Route path="/checklist" element={loginRedirect} />
                    <Route path="/ai-helper" element={loginRedirect} />
                    <Route path="/admin/diagnostics" element={loginRedirect} />
                    <Route path="*" element={<Navigate to="/" replace />} />
                </Routes>
            </Suspense>
        );
    }

    const redirectTarget = resolvePostAuthRedirect(location.state);

    return (
        <Routes>
            <Route
                path="/"
                element={<Navigate to={redirectTarget} replace />}
            />
            <Route
                path="/login"
                element={<Navigate to={redirectTarget} replace />}
            />
            <Route
                path="/register"
                element={<Navigate to={redirectTarget} replace />}
            />
            <Route element={<AuthenticatedLayout />}>
                <Route path="/intro" element={<IntroductionPage />} />
                <Route path="/problems" element={<ProblemsPage />} />
                <Route path="/checklist" element={<ChecklistPage />} />
                <Route path="/ai-helper" element={<AiHelperPage />} />
                <Route
                    path="/admin/diagnostics"
                    element={
                        isAdmin ? (
                            <AdminDiagnosticsPage />
                        ) : (
                            <Navigate to="/intro" replace />
                        )
                    }
                />
                <Route path="*" element={<NotFoundPage />} />
            </Route>
        </Routes>
    );
}
