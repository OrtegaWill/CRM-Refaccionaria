# Cascarón (resumen)

- **Estructura:** `cascaron.html` (cabecera con logo y nombre de la empresa, riel, área de trabajo, barra de estado). Rejilla en `cascaron.css`; medidas solo de tokens.
- **DEC-255, desplazamiento de página:** el cascarón crece (`min-height: 100vh`); la barra vertical es la de la ventana. `.area-trabajo` no tiene `overflow`; la pantalla enrutada (`router-outlet + *`, en `styles.css`) llena el alto libre. Cabecera y barra de estado `sticky`; riel `sticky` con `overflow-y:auto`. `min-width: var(--ancho-minimo)` (960 px): por debajo aparece la barra horizontal de la página.
- **Colores:** `--riel-fondo`, `--panel-fondo`, `--riel-hover` (tokens). Hover y activo con el mismo fondo; el activo, además, en negrita y con barra lateral.
- **Logo:** `public/emblema.png`, sin recuadro, `max-height` = cabecera − margen. **Nombre de empresa:** `SesionServicio.contextoDeSesion()` (`GET /core/sesiones/contexto`, IT-492 e IT-493): para todos los usuarios, sin permiso, una vez por usuario con la sesión activa (se limpia al cambiar de usuario); el nombre de la sucursal queda en una señal sin lugar en la cabecera. Con error (403, 404, red) o forma distinta no se muestra nombre. Se pinta como texto.
- **Trampas:** una regla de `z-index` va por token (`--z-barras`); la sombra o el color escritos a mano rompen `valores-sueltos`.
