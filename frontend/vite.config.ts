/// <reference types="vitest/config" />
import { fileURLToPath, URL } from 'node:url';
import { tanstackRouter } from '@tanstack/router-plugin/vite';
import react from '@vitejs/plugin-react';
import { defineConfig, loadEnv } from 'vite';

const src = (path: string): string => fileURLToPath(new URL(`./src/${path}`, import.meta.url));

/**
 * The web app's content policy (PRD §10): only its own scripts run, and nothing is fetched from
 * elsewhere. Production builds only: the dev server injects inline scripts for hot reload. The
 * production web server also sends it as a header, with frame-ancestors (not allowed in a meta tag).
 */
export const contentSecurityPolicy = [
    "default-src 'self'",
    "script-src 'self'",
    "style-src 'self' 'unsafe-inline'", // MUI (Emotion) adds its styles at runtime
    "img-src 'self' data: blob:",
    "font-src 'self'",
    "connect-src 'self'",
    // eSewa's checkout is a form posted to eSewa (test and live addresses).
    "form-action 'self' https://rc-epay.esewa.com.np https://epay.esewa.com.np",
    "object-src 'none'",
    "base-uri 'self'",
].join('; ');

export default defineConfig(({ mode }) => {
    const env = loadEnv(mode, process.cwd(), '');
    // Local backend (launchSettings "http" profile). Override with VITE_API_PROXY_TARGET.
    const apiTarget = env.VITE_API_PROXY_TARGET ?? 'http://localhost:5246';

    return {
        plugins: [
            // Must run before the React plugin. Generates src/routeTree.gen.ts from src/routes
            // and splits each route into its own chunk (lazy loading).
            tanstackRouter({ target: 'react', autoCodeSplitting: true }),
            react(),
            {
                name: 'content-security-policy',
                apply: 'build',
                transformIndexHtml: (html: string): string =>
                    html.replace(
                        '<head>',
                        `<head>\n        <meta http-equiv="Content-Security-Policy" content="${contentSecurityPolicy}" />`,
                    ),
            },
        ],
        resolve: {
            alias: {
                '@': src(''),
                '~types': src('types'),
                '~components': src('components'),
                '~features': src('features'),
            },
        },
        build: {
            rolldownOptions: {
                output: {
                    // Large, rarely-changing libraries get their own chunks so browsers keep them
                    // cached across app releases; only the app chunk changes on each deploy.
                    codeSplitting: {
                        groups: [
                            {
                                name: 'react',
                                test: /node_modules[\\/](react|react-dom|scheduler)[\\/]/,
                            },
                            {
                                name: 'mui',
                                test: /node_modules[\\/](@mui|@emotion|@popperjs)[\\/]/,
                            },
                            { name: 'tanstack', test: /node_modules[\\/]@tanstack[\\/]/ },
                        ],
                    },
                },
            },
        },
        server: {
            port: 5173,
            strictPort: true,
            // Same-origin in development: the browser calls /api on the Vite server, which
            // forwards to the API. No CORS needed; production uses the same single-origin layout.
            proxy: {
                '/api': { target: apiTarget, changeOrigin: true },
                '/health': { target: apiTarget, changeOrigin: true },
            },
        },
        // `vite preview` serves the production build (with its content policy) the same way, for
        // the end-to-end tests (e2e/, scripts/test-e2e.sh).
        preview: {
            port: 4173,
            strictPort: true,
            proxy: {
                '/api': { target: apiTarget, changeOrigin: true },
                '/health': { target: apiTarget, changeOrigin: true },
            },
        },
        test: {
            environment: 'jsdom',
            globals: true,
            setupFiles: ['./src/test/setup.ts'],
            include: ['src/**/*.test.{ts,tsx}'], // e2e/ belongs to Playwright
            css: false,
            restoreMocks: true,
        },
    };
});
