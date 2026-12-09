# Cascarón (resumen)

- **Estructura:** `cascaron.html` (cabecera con logo y nombre de la empresa, riel, área de trabajo, barra de estado). Rejilla en `cascaron.css`; medidas solo de tokens.
- **DEC-255, desplazamiento de página:** el cascarón crece (`min-height: 100vh`); la barra vertical es la de la ventana. `.area-trabajo` no tiene `overflow`; la pantalla enrutada (`router-outlet + *`, en `styles.css`) llena el alto libre. Cabecera y barra de estado `sticky`; riel `sticky` con `overflow-y:auto`. `min-width: var(--ancho-minimo)` (960 px): por debajo aparece la barra horizontal de la página.
- **Colores:** `--riel-fondo`, `--panel-fondo`, `--riel-hover` (tokens). Hover y activo con el mismo fondo; el activo, además, en negrita y con barra lateral.
- **Logo:** `public/emblema.png`, sin recuadro, `max-height` = cabecera − margen. **Nombre de empresa:** `AdministracionServicio.obtenerEmpresaPropia()` (`GET /core/empresas`, `razonSocial`); solo con `core.sucursal.administrar` (la ruta lo pide); sin permiso o con error no se muestra nombre.
- **Trampas:** una regla de `z-index` va por token (`--z-barras`); la sombra o el color escritos a mano rompen `valores-sueltos`.
