/// <reference types="vitest/config" />
import { fileURLToPath, URL } from 'node:url';
import { tanstackRouter } from '@tanstack/router-plugin/vite';
import react from '@vitejs/plugin-react';
import { defineConfig, loadEnv } from 'vite';

const src = (path: string): string => fileURLToPath(new URL(`./src/${path}`, import.meta.url));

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
        test: {
            environment: 'jsdom',
            globals: true,
            setupFiles: ['./src/test/setup.ts'],
            css: false,
            restoreMocks: true,
        },
    };
});
