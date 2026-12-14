// Proxy de desarrollo del portal (IT-635): solo `/api/v1/portal` va al central. La dirección del central sale de
// PORTAL_CENTRAL; sin ella, http://127.0.0.1:5090 (el central se arranca con ASPNETCORE_URLS igual). No se usa el 5000:
// en macOS lo ocupa el receptor de AirPlay.
export default {
  '/api/v1/portal': {
    target: process.env['PORTAL_CENTRAL'] ?? 'http://127.0.0.1:5090',
    secure: false,
    changeOrigin: false,
  },
};
