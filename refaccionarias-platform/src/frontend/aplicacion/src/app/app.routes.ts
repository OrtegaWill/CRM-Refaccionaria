import { Routes } from '@angular/router';
import { SECCIONES } from './cascaron/menu';
import { rutasMuestra } from './muestra.rutas';
import { PantallaPendiente } from './pantalla-pendiente/pantalla-pendiente';

/**
 * Inicio y una ruta por sección del riel, todas con la pantalla «pendiente» hasta que llegue la
 * entrega de cada módulo (POS y administración quedan fuera de IT-012).
 */
export const routes: Routes = [
  {
    path: '',
    pathMatch: 'full',
    title: 'Inicio',
    component: PantallaPendiente,
    data: { titulo: 'Inicio' },
  },
  ...SECCIONES.map((s) => ({
    path: s.ruta.slice(1),
    title: s.titulo,
    component: PantallaPendiente,
    data: { titulo: s.titulo },
  })),
  ...rutasMuestra,
];
