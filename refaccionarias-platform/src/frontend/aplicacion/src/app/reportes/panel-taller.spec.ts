import { TestBed } from '@angular/core/testing';
import { RouterTestingHarness } from '@angular/router/testing';
import { SesionServicio } from '@nucleo';
import { violacionesAxe } from '@ui/pruebas/axe';
import { API, asentar, configurar, limpiar, respuestaDeInicio } from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import { DEF_VENTAS, LISTA, REP } from './datos-de-prueba';
import { rutasReportes } from './rutas';

/** IT-581 (US-REP-005, CP-REP-54): el panel del taller. Datos inventados y literales propios (L4). */
const URL = '/api/v1/rep/taller';

const DATOS = {
  hoy: '2030-06-15',
  periodo: { desde: '2030-06-01', hasta: '2030-06-15', zona: 'America/Mexico_City' },
  generadoEn: '2030-06-15T18:00:00Z',
  moneda: 'USD',
  abiertas: [
    { estado: 'recibida', total: 2 },
    { estado: 'enEsperaRefaccion', total: 1 },
  ],
  terminadas: 2,
  pendientes: {
    numero: 1,
    importe: 2417.63,
    elementos: [
      {
        presupuestoId: 'p-1',
        ordenId: 'o-1',
        folio: 'S4 v1',
        cliente: 'Cliente Ficticio',
        enviadoEn: '2030-06-10T18:00:00Z',
        dias: 5,
        importe: 2417.63,
        moneda: 'USD',
      },
    ],
  },
  cumplimiento: { numerador: 2, denominador: 3, razon: 0.6667 },
  avisos: [],
};

const SIN_NADA = {
  ...DATOS,
  abiertas: [],
  terminadas: 0,
  pendientes: { numero: 0, elementos: [] },
  cumplimiento: { numerador: 0, denominador: 0, razon: null },
};

async function montar(
  concedidos: string[],
  banderas: Record<string, boolean> = { taller: true },
  lista: object = LISTA(DEF_VENTAS),
) {
  const ctl = configurar(rutasReportes, { banderas: { rep: true, ...banderas } });
  const p = TestBed.inject(SesionServicio).iniciar('ana', 'secreta-123');
  ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
  await p;
  ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: permisos(...concedidos) });
  await Promise.resolve();
  const h = await RouterTestingHarness.create();
  const nav = h.navigateByUrl('/reportes');
  for (let i = 0; i < 400; i++) {
    await new Promise((r) => setTimeout(r));
    const q = ctl.match(REP);
    if (q.length) {
      q[0].flush(lista);
      break;
    }
  }
  await nav;
  await asentar(h.fixture);
  return { ctl, el: h.fixture.nativeElement as HTMLElement, f: h.fixture };
}

const peticiones = (ctl: ReturnType<typeof configurar>) =>
  ctl.match((r) => r.url === URL || r.urlWithParams.startsWith(URL));

const texto = (el: HTMLElement, i: string) =>
  el.querySelector(`[data-indicador="${i}"]`)!.textContent!.replace(/\s+/g, ' ').trim();

describe('Panel de indicadores del taller (IT-581, CP-REP-54)', () => {
  afterEach(limpiar);

  it('pide sin periodo, muestra los cuatro indicadores y consulta otro periodo con los atajos del hoy del servidor', async () => {
    const { ctl, el, f } = await montar(['rep.taller.consultar']);
    const primera = peticiones(ctl);
    expect(primera.map((x) => x.request.urlWithParams)).toEqual([URL]);
    expect(el.querySelector('ui-esqueleto')).not.toBeNull();
    primera[0].flush(DATOS);
    await asentar(f);
    expect(
      [...el.querySelectorAll('[data-indicador="abiertas"] li')].map((x) => x.textContent!.trim()),
    ).toEqual(['Recibida: 2', 'En espera de refacción: 1']);
    expect(texto(el, 'terminadas')).toContain('2');
    expect(texto(el, 'cumplimiento')).toContain('66.67 %');
    expect(texto(el, 'cumplimiento')).toContain('2 de 3 a tiempo');
    expect(texto(el, 'pendientes')).toContain('2,417.63 USD');
    expect(texto(el, 'pendientes')).toContain('S4 v1 · Cliente Ficticio · 5 días · 2,417.63 USD');
    expect(await violacionesAxe(el)).toEqual([]);

    (el.querySelector('[data-atajo="mesAnterior"]') as HTMLButtonElement).click();
    await asentar(f);
    (el.querySelector('[data-consultar-taller]') as HTMLButtonElement).click();
    await asentar(f);
    const segunda = peticiones(ctl);
    expect(segunda.map((x) => x.request.urlWithParams)).toEqual([
      `${URL}?desde=2030-05-01&hasta=2030-05-31`,
    ]);
  });

  it('sin denominador dice «Sin datos», no 0 %; sin importes no muestra ninguno', async () => {
    const { ctl, el, f } = await montar(['rep.taller.consultar']);
    peticiones(ctl)[0].flush({
      ...SIN_NADA,
      terminadas: 1,
      pendientes: {
        numero: 1,
        elementos: [
          {
            presupuestoId: 'p-2',
            ordenId: 'o-2',
            folio: 'S5 v1',
            cliente: 'Otro Ficticio',
            enviadoEn: '2030-06-13T18:00:00Z',
            dias: 1,
          },
        ],
      },
    });
    await asentar(f);
    expect(texto(el, 'cumplimiento')).toContain('Sin datos');
    expect(el.textContent).not.toContain('%');
    expect(texto(el, 'pendientes')).toContain('S5 v1 · Otro Ficticio · 1 día');
    expect(el.textContent).not.toContain('USD');
  });

  it('vacío, y un aviso de otras monedas se ve', async () => {
    const { ctl, el, f } = await montar(['rep.taller.consultar']);
    peticiones(ctl)[0].flush({
      ...SIN_NADA,
      avisos: [{ codigo: 'rep.taller.otras_monedas', mensaje: 'El importe solo suma USD.' }],
    });
    await asentar(f);
    expect(el.querySelector('[data-taller-vacio]')).not.toBeNull();
    expect(el.querySelector('[data-aviso]')!.textContent).toContain('solo suma USD');
    expect(await violacionesAxe(el)).toEqual([]);
  });

  it('error con reintento; sin permiso no ofrece reintentar', async () => {
    const { ctl, el, f } = await montar(['rep.taller.consultar']);
    peticiones(ctl)[0].flush(
      { codigo: 'core.operacion.reintentable' },
      { status: 500, statusText: 'x' },
    );
    await asentar(f);
    const reintentar = el.querySelector('[data-error-taller] button') as HTMLButtonElement;
    reintentar.click();
    await asentar(f);
    peticiones(ctl)[0].flush({ codigo: 'core.permiso.denegado' }, { status: 403, statusText: 'x' });
    await asentar(f);
    expect(el.querySelector('[data-error-taller]')!.textContent).toContain('No tienes permiso');
    expect(el.querySelector('[data-error-taller] button')).toBeNull();
  });

  it('sin el módulo tal no se ofrece', async () => {
    const { ctl, el, f } = await montar(['rep.taller.consultar']);
    peticiones(ctl)[0].flush(
      { codigo: 'core.modulo.deshabilitado' },
      { status: 403, statusText: 'x' },
    );
    await asentar(f);
    expect(el.querySelector('[data-panel-taller]')).toBeNull();
    expect(el.querySelector('[data-reporte]')).not.toBeNull();
  });

  it('sin el módulo tal y sin ningún reporte dice «Sin reportes», no deja la página vacía', async () => {
    const { ctl, el, f } = await montar(['rep.taller.consultar'], { taller: true }, LISTA());
    peticiones(ctl)[0].flush(
      { codigo: 'core.modulo.deshabilitado' },
      { status: 403, statusText: 'x' },
    );
    await asentar(f);
    expect(el.querySelector('[data-panel-taller]')).toBeNull();
    expect(el.querySelector('[data-sin-reportes]')).not.toBeNull();
    expect(await violacionesAxe(el)).toEqual([]);
  });

  it('sin rep.taller.consultar no hay panel ni petición', async () => {
    const { ctl, el } = await montar(['rep.ventas.consultar']);
    expect(el.querySelector('[data-panel-taller]')).toBeNull();
    expect(peticiones(ctl)).toEqual([]);
  });

  it('con la bandera taller apagada no hay panel ni petición', async () => {
    const { ctl, el } = await montar(['rep.taller.consultar', 'rep.ventas.consultar'], {});
    expect(el.querySelector('[data-panel-taller]')).toBeNull();
    expect(peticiones(ctl)).toEqual([]);
  });
});
