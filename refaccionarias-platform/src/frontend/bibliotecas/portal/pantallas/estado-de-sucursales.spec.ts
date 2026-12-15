import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { interceptorDelPortal } from '../portal.interceptor';
import { rutasDelPortal } from '../portal.rutas';
import { SesionDelPortal } from '../sesion-del-portal';

const P = '/api/v1/portal';

async function montar(nivel: 'contrasena' | 'completa' = 'completa') {
  TestBed.configureTestingModule({
    providers: [
      provideHttpClient(withInterceptors([interceptorDelPortal])),
      provideHttpClientTesting(),
      provideRouter([{ path: 'portal', children: rutasDelPortal }]),
    ],
  });
  const sesion = TestBed.inject(SesionDelPortal);
  sesion.entro('marca-uno');
  if (nivel === 'completa') sesion.completo('marca-dos');
  const harness = await RouterTestingHarness.create('/portal/estado');
  const ctl = TestBed.inject(HttpTestingController);
  const raiz = (): HTMLElement => harness.fixture.nativeElement;
  const listo = async () => {
    for (let i = 0; i < 4; i++) {
      await new Promise((r) => setTimeout(r));
      harness.fixture.detectChanges();
    }
    await harness.fixture.whenStable();
  };
  await listo();
  const actualizar = () =>
    Array.from(raiz().querySelectorAll('button')).find(
      (b) => b.textContent?.trim() === 'Actualizar',
    )!;
  const filas = () => Array.from(raiz().querySelectorAll<HTMLElement>('[data-sucursal]'));
  return { ctl, raiz, listo, actualizar, filas };
}

const informado = (sucursalId: string, nombre: string, estado: string, mas: object = {}) => ({
  sucursalId,
  nombre,
  estado,
  enlace: 'activo',
  ultimaLlamada: null,
  version: null,
  pendientes: null,
  disco: null,
  respaldo: null,
  desfaseSegundos: null,
  desfaseMarcado: false,
  alerta: null,
  alertaEn: null,
  recibidoHasta: null,
  aplicadoHasta: null,
  revisionesAbiertas: 0,
  ...mas,
});

async function abrir(estados: object[]) {
  const m = await montar();
  m.ctl.expectOne(`${P}/sucursales/estado`).flush({ elementos: estados });
  await m.listo();
  return m;
}

/** El valor de un dato del detalle de una fila. */
const dato = (fila: HTMLElement, nombre: string) =>
  Array.from(fila.querySelectorAll('dt'))
    .find((t) => t.textContent?.trim() === nombre)!
    .nextElementSibling!.textContent!.trim();

describe('Portal: estado de las sucursales (IT-651; SPEC-SYN-003 §7.5; FR-SYN-012)', () => {
  it('cada estado con su sucursal, primero las que no están al día y luego por nombre; axe', async () => {
    const m = await abrir([
      informado('s-6', 'Faro', 'sinEnlace'),
      informado('s-5', 'Este', 'actualizacionNecesaria'),
      informado('s-4', 'Delta', 'atrasada'),
      informado('s-3', 'Centro', 'conError'),
      informado('s-2', 'Bravo', 'sinConexion'),
      informado('s-1', 'Alameda', 'alDia'),
    ]);
    const vistas = m.filas().map((f) => ({
      nombre: f.querySelector('h2')!.textContent!.trim(),
      estado: f.querySelector('ui-insignia')!.textContent!.trim(),
      sugerencia: f.querySelector('[data-sugerencia]')?.textContent?.trim() ?? null,
    }));
    expect(vistas).toEqual([
      {
        nombre: 'Bravo',
        estado: 'Sin conexión',
        sugerencia:
          'Revisar internet o el servidor. La sucursal puede estar vendiendo con normalidad.',
      },
      { nombre: 'Centro', estado: 'Con error', sugerencia: 'Abrir el detalle.' },
      { nombre: 'Delta', estado: 'Atrasada', sugerencia: 'Esperar o revisar la velocidad.' },
      {
        nombre: 'Este',
        estado: 'Actualización necesaria',
        sugerencia: 'Actualizar con el instalador.',
      },
      { nombre: 'Faro', estado: 'Sin enlazar', sugerencia: null },
      { nombre: 'Alameda', estado: 'Al día', sugerencia: null },
    ]);
    expect(m.raiz().querySelector('a[href="/portal/estado"]')).not.toBeNull();
    expect(await violacionesAxe(m.raiz())).toEqual([]);
  });

  it('mutación 1: lo no informado dice «sin dato», nunca 0', async () => {
    const m = await abrir([informado('s-1', 'Centro', 'sinConexion')]);
    const fila = m.filas()[0]!;
    for (const nombre of [
      'Última llamada',
      'Versión',
      'Pendientes',
      'Disco',
      'Último respaldo',
      'Desfase del reloj',
    ])
      expect(dato(fila, nombre), nombre).toBe('sin dato');
    expect(dato(fila, 'Alerta')).toBe('ninguna');
    expect(dato(fila, 'Revisiones abiertas')).toBe('0');
  });

  it('muestra el detalle informado, con el 0 real como 0', async () => {
    const m = await abrir([
      informado('s-1', 'Centro', 'conError', {
        ultimaLlamada: '2026-12-14T16:00:00Z',
        version: '1.4.2',
        pendientes: 0,
        disco: { libre: 7 },
        respaldo: '2026-12-13',
        desfaseSegundos: -95,
        desfaseMarcado: true,
        alerta: 'syn.alerta.ficticia',
        revisionesAbiertas: 3,
      }),
    ]);
    const fila = m.filas()[0]!;
    expect(dato(fila, 'Última llamada')).toContain('14/12/26');
    expect(dato(fila, 'Versión')).toBe('1.4.2');
    expect(dato(fila, 'Pendientes')).toBe('0');
    expect(dato(fila, 'Disco')).toBe('{"libre":7}');
    expect(dato(fila, 'Último respaldo')).toBe('2026-12-13');
    expect(dato(fila, 'Desfase del reloj')).toBe('-95 s (reloj mal)');
    expect(dato(fila, 'Alerta')).toBe('syn.alerta.ficticia');
    expect(dato(fila, 'Revisiones abiertas')).toBe('3');
  });

  it('mutación 2: un 403 o un error se dicen, nunca se ven como lista vacía; «Actualizar» relee', async () => {
    const m = await montar();
    m.ctl
      .expectOne(`${P}/sucursales/estado`)
      .flush({ codigo: 'core.permiso.denegado', mensaje: 'x' }, { status: 403, statusText: 'x' });
    await m.listo();
    expect(m.raiz().textContent).toContain('No tienes permiso para ver esta lista.');
    expect(m.raiz().textContent).not.toContain('No hay sucursales');
    expect(await violacionesAxe(m.raiz())).toEqual([]);

    m.actualizar().click();
    m.ctl
      .expectOne(`${P}/sucursales/estado`)
      .flush({ mensaje: 'x' }, { status: 500, statusText: 'x' });
    await m.listo();
    expect(m.raiz().textContent).toContain('No se pudieron cargar los estados');
    expect(m.raiz().textContent).not.toContain('No hay sucursales');

    m.actualizar().focus();
    m.actualizar().click();
    m.actualizar().click();
    m.ctl.expectOne(`${P}/sucursales/estado`).flush({ elementos: [] });
    await m.listo();
    expect(m.raiz().textContent).toContain('No hay sucursales a tu alcance');
    expect(m.raiz().ownerDocument.activeElement).toBe(m.actualizar());
    m.ctl.verify();
  });

  it('IT-652: el nombre viene del estado; no pide `GET /sucursales`, que exige administrar', async () => {
    const m = await montar();
    m.ctl.expectNone(`${P}/sucursales`);
    m.ctl
      .expectOne(`${P}/sucursales/estado`)
      .flush({ elementos: [informado('s-1', 'Norte Ficticia', 'alDia')] });
    await m.listo();
    expect(m.filas()[0]!.querySelector('h2')!.textContent!.trim()).toBe('Norte Ficticia');
    m.ctl.verify();
  });

  it('mutación 3: con solo la contraseña no abre ni pide nada', async () => {
    const m = await montar('contrasena');
    expect(TestBed.inject(Router).url).toBe('/portal/segundo-factor');
    m.ctl.expectNone(`${P}/sucursales/estado`);
    m.ctl.expectNone(`${P}/sucursales`);
    expect(m.raiz().querySelector('app-portal-estado')).toBeNull();
  });
});
