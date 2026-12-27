import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { vi } from 'vitest';
import { SesionServicio } from '@nucleo';
import { SuperposicionServicio } from '@ui';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  capa,
  configurar,
  limpiar,
  respuestaDeInicio,
} from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import { REP } from './datos-de-prueba';
import { ExportacionesPanel } from './exportaciones-panel';
import { rutasReportes } from './rutas';

/**
 * «Mis exportaciones» con la lista vacía ofrece el siguiente paso (IT-974; diseno-interfaz.md §4, SPEC-REP-001 §6.1).
 * Tab/Enter: el botón es un BUTTON nativo, alcanzable y activable con Enter (equivalencia, como en teclado.spec.ts).
 */
const EXPORTACION = {
  id: 'e-1',
  reporte: 'ventas',
  titulo: 'Ventas por periodo',
  filtros: {},
  formato: 'xlsx',
  estado: 'lista',
  solicitadoEn: '2026-12-03T10:00:00-06:00',
};

async function abrir(datos: unknown[]) {
  const ctl = configurar(rutasReportes, { banderas: { rep: true } });
  const p = TestBed.inject(SesionServicio).iniciar('ana', 'secreta-123');
  ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
  await p;
  ctl
    .expectOne(`${API}/core/sesiones/permisos`)
    .flush({ permisos: permisos('rep.ventas.consultar') });
  await Promise.resolve();
  const h = await RouterTestingHarness.create();
  TestBed.inject(SuperposicionServicio).abrirPanel(ExportacionesPanel, {
    titulo: 'Mis exportaciones',
  });
  await asentar(h.fixture);
  ctl
    .expectOne((r) => r.url === `${REP}/exportaciones`)
    .flush({ datos, pagina: 1, tamano: 20, total: datos.length });
  await asentar(h.fixture);
  const panel = capa().querySelector('.ui-panel-lateral') as HTMLElement;
  return { panel, f: h.fixture };
}

describe('Panel «Mis exportaciones» sin exportaciones (IT-974)', () => {
  afterEach(() => {
    vi.restoreAllMocks();
    limpiar();
  });

  it('NFR-USA-01: lista vacía muestra «Ir a los reportes», botón nativo alcanzable, axe limpio', async () => {
    const { panel } = await abrir([]);
    const b = panel.querySelector('[data-ir-reportes]') as HTMLButtonElement;
    expect(b).not.toBeNull();
    expect(b.tagName).toBe('BUTTON');
    expect(b.type).toBe('button');
    expect(b.textContent).toContain('Ir a los reportes');
    expect(b.tabIndex).toBeGreaterThanOrEqual(0);
    expect(await violacionesAxe(panel)).toEqual([]);
  });

  it('NFR-USA-01: activar el botón (Enter equivale a click) cierra el panel y va a /reportes', async () => {
    const { panel, f } = await abrir([]);
    const nav = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    (panel.querySelector('[data-ir-reportes]') as HTMLButtonElement).click();
    await asentar(f);
    expect(nav).toHaveBeenCalledWith('/reportes');
    expect(capa().querySelector('.ui-panel-lateral')).toBeNull();
  });

  it('NFR-USA-01: con filas no aparece el botón', async () => {
    const { panel } = await abrir([EXPORTACION]);
    expect(panel.querySelector('[data-ir-reportes]')).toBeNull();
    expect(panel.querySelector('[data-descargar]')).not.toBeNull();
  });
});
