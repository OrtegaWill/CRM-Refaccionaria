# Guía de implementación en Angular

2026-11-30 — Estado: **línea aprobada** con el diseño (DEC-065). Se aplica dentro de la iteración de la aplicación web (IT-002) y siguiendo el método SDD del expediente. No es un plan técnico aprobado: los detalles se fijan en el plan de cada iteración.

## 1. Librerías

| Necesidad | Recomendación | Motivo |
|---|---|---|
| Comportamiento de componentes (overlays, foco, teclado, listas virtuales) | Angular CDK | Da accesibilidad y teclado sin imponer apariencia. Licencia MIT |
| Apariencia | Componentes propios sobre `tokens.css` | La identidad visual es propia; adaptar un tema de Angular Material o PrimeNG costaría más que construir sobre el CDK |
| Utilidades CSS tipo Tailwind | No usar | Mezclarlas con tokens y componentes propios duplica la fuente de verdad |
| Iconos | Lucide, paquete `@lucide/angular` (el paquete `lucide-angular` solo admite hasta Angular 21; DEC-071) | Trazo uniforme, como el del prototipo. Licencia ISC |
| Fuentes | Inter y JetBrains Mono incluidas en la aplicación | Licencia SIL Open Font License; la sucursal debe funcionar sin internet |

No mezclar bibliotecas visuales. Toda dependencia nueva pasa por la prueba de licencias del servidor (sin GPL) y su equivalente en el cliente.

## 2. Estructura

Coincide con `refaccionarias-platform/docs/04-architecture/arquitectura-modular.md` §8:

```text
src/frontend/
  aplicacion/                  cascarón: barra superior, riel o barra lateral, barra de estado, rutas
  bibliotecas/
    ui/                        Design System: tokens, componentes, patrones (sin lógica de negocio)
      tokens/tokens.css
      boton/  campo/  busqueda/  insignia/  aviso/  tabla-datos/  panel-lateral/  dialogo/
      paleta-comandos/  estado-conexion/  tecla/  estado-vacio/  esqueleto/
    nucleo/                    sesión, permisos, atajos, conexión, servicios comunes
    pos/  terceros/  catalogo/  inventarios/  taller/ …   una biblioteca de carga diferida por módulo
```

Reglas:

- `ui` no importa nada de negocio.
- Los módulos de negocio no definen estilos propios fuera de `ui` salvo el layout de su pantalla.
- Componentes independientes (*standalone*), señales para el estado local y detección de cambios `OnPush`.

### 2.1 Componentes base, en orden de construcción

1. Tokens y tema: claro y oscuro por clase en la raíz, con la preferencia del usuario guardada.
2. Botón, campo, insignia, aviso, tecla.
3. Búsqueda principal: normalización de códigos y tolerancia a error en el servidor, no solo en el cliente.
4. Tabla de datos, con lista virtual del CDK para catálogos grandes.
5. Panel lateral y diálogo sobre `Overlay` del CDK, con foco atrapado y `Esc`.
6. Paleta de comandos y servicio de atajos.
7. Estado de conexión, conectado al servicio de sincronización.

## 3. Atajos de teclado

- **Un servicio de atajos en `nucleo`** con alcances: global, pantalla y diálogo. El diálogo abierto tiene prioridad.
- **Escucha** a nivel del documento con `HostListener('document:keydown')` en el cascarón, y llama a `preventDefault` solo para las teclas registradas.
- **Teclas de función:** `F2`, `F3`, `F4`, `F8` y `F9` (ver `README.md` §8). Evitar `F1` (ayuda del navegador), `F5` (recargar), `F6` (barra de direcciones), `F7` (navegación con cursor), `F10`, `F11` y `F12`.
- **Validación:** la lista se prueba en la aplicación instalada (PWA) y en el sistema operativo real de las cajas antes de fijarla.
- **Escáner de código de barras:** se comporta como teclado y termina con Enter, así que el foco vuelve a la búsqueda tras cada acción.

## 4. Accesibilidad

- Elementos nativos: `button`, `a`, `input` con `label`. Nada de `click` sobre `div`.
- Foco visible con el token `--focus` en todo control.
- Los diálogos y paneles atrapan el foco y lo devuelven al cerrarse (`cdkTrapFocus`, `FocusMonitor`).
- Los avisos de estado (toast, conexión) van en una región `aria-live="polite"`; los errores que bloquean, en `role="alert"`.
- Los estados nunca se comunican solo con color.
- Se respeta «reducir movimiento».
- Objetivos táctiles de 44 px como mínimo con `pointer: coarse`.

## 5. Operación sin conexión

Coherente con ADR-012 y DEC-038 del expediente:

- La aplicación web la sirve el servidor de la sucursal y funciona sin internet.
- La terminal no guarda datos de negocio.
- El estado de conexión distingue tres cosas:
  - servidor de sucursal disponible o no: bloquea el cobro;
  - internet disponible o no: no bloquea;
  - estado de la bandeja de salida hacia central: pendientes, enviando, error.
- La confirmación de venta muestra siempre si la venta ya está en central o solo en la sucursal.
- Lo capturado en pantalla se conserva en memoria si se pierde el servidor de sucursal, y se avisa que no se puede cobrar.

## 6. Pruebas de la interfaz

- **Componentes:** cada estado del Design System tiene su prueba (normal, foco, error, deshabilitado, vacío, cargando).
- **Accesibilidad:** análisis automático en la integración continua y revisión manual con teclado en cada iteración.
- **Extremo a extremo:** la venta de mostrador de tres productos y el cobro de una orden, con navegador automatizado y solo teclado.
- **Contraste:** los pares de `tokens.css` se verifican con una prueba si cambian.
