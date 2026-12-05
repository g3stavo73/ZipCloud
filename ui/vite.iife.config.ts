import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";

export default defineConfig({
  plugins: [react()],
  define: {
    "process.env.NODE_ENV": JSON.stringify("production"),
  },
  build: {
    emptyOutDir: false,
    lib: {
      entry: "src/index.tsx",
      name: "ZipCloudUI",
      formats: ["iife"],
      fileName: () => "zipcloud-ui.js",
    },
    cssCodeSplit: false,
    rollupOptions: {
      output: {
        assetFileNames: "zipcloud-ui.[ext]",
      },
    },
  },
});
