import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { SesionServicio } from '@nucleo';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  configurar,
  conSesion,
  escribir,
  limpiar,
  campoPorEtiqueta,
  respuestaDeInicio,
} from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { VEN } from '../../pruebas/ven';
import { routes } from '../app.routes';
import { Devoluciones } from './devoluciones';

const URL = `${VEN}/devoluciones`;
const tick = () => new Promise((r) => setTimeout(r));
async function vueltas(f: Parameters<typeof asentar>[0]) {
  for (let i = 0; i < 4; i++) {
    await asentar(f);
    await tick();
  }
}
const FILA = {
  id: 'dv-1',
  folio: 'DV-000017',
  documentoId: 'do-1',
  documentoFolio: 'V-000102',
  estado: 'registrada',
  importeDevolucion: 1160.5,
  desglose: {
    absorbidoPorSaldoPendiente: 0,
    absorbidoPorCredito: 0,
    aResolver: 1160.5,
    aPagosDeCaja: 1160.5,
    aSaldoFavorAplicado: 0,
    aAnticipos: 0,
  },
  resolucion: 'reembolso',
  lineas: [],
  devueltoTotal: false,
  version: 1,
  creadoEn: '2026-12-08T10:00:00-06:00',
};

async function abrir(concedidos: string[]) {
  const ctl = configurar([], { banderas: { venPos: true, devoluciones: true } });
  await conSesion(ctl, permisos(...concedidos));
  const f = TestBed.createComponent(Devoluciones);
  f.detectChanges();
  await vueltas(f);
  return { ctl, f, el: f.nativeElement as HTMLElement };
}

function responderZona(ctl: Awaited<ReturnType<typeof abrir>>['ctl'], zonaHoraria?: string) {
  ctl
    .expectOne((r) => r.url.endsWith('/core/sesiones/contexto'))
    .flush({
      empresa: { id: 'e-1', nombre: 'Empresa de ejemplo' },
      sucursal: { id: 's-1', codigo: 'CEN', nombre: 'Centro', zonaHoraria },
    });
}

describe('Devoluciones de venta: lista (IT-477; SPEC-VEN-003 §5.1; AC-VEN-08, CP-VEN-08)', () => {
  afterEach(limpiar);

  it('CP-VEN-08: pide GET /ven/devoluciones con página y tamaño y pinta folio, documento, importe y resolución', async () => {
    const { ctl, f, el } = await abrir(['ven.devolucion.registrar']);
    const q = ctl.expectOne((r) => r.url === URL);
    expect(q.request.method).toBe('GET');
    expect(q.request.params.get('pagina')).toBe('1');
    expect(q.request.params.has('folio')).toBe(false);
    q.flush(pagina([FILA]));
    await vueltas(f);
    const t = el.textContent ?? '';
    expect(t).toContain('DV-000017');
    expect(t).toContain('V-000102');
    expect(t).toContain('1,160.50');
    expect(t).toContain('Reembolso en caja');
    expect(t).toContain('Registrada');
    expect(await violacionesAxe(el)).toEqual([]);
    ctl.match(() => true);
  });

  it('AC-VEN-08: el folio y las fechas viajan como filtros y las fechas mal escritas o futuras no consultan', async () => {
    const { ctl, f, el } = await abrir(['rep.ventas.consultar']);
    responderZona(ctl, 'America/Mexico_City');
    ctl.expectOne((r) => r.url === URL).flush(pagina([FILA]));
    await vueltas(f);
    escribir(campoPorEtiqueta(el, 'Folio') as HTMLInputElement, 'DV-000017');
    escribir(campoPorEtiqueta(el, 'Desde (AAAA-MM-DD)') as HTMLInputElement, '2026-12-01');
    await vueltas(f);
    const q = ctl.expectOne((r) => r.url === URL);
    expect(q.request.params.get('folio')).toBe('DV-000017');
    expect(q.request.params.get('desde')).toBe('2026-12-01');
    q.flush(pagina([]));
    await vueltas(f);
    escribir(campoPorEtiqueta(el, 'Hasta (AAAA-MM-DD)') as HTMLInputElement, '2999-01-01');
    await vueltas(f);
    ctl.expectNone((r) => r.url === URL);
    expect(el.textContent).toContain('no puede ser después de hoy');
    ctl.match(() => true);
  });

  // A las 10:30 UTC del 10 de marzo el aparato está en el 10; Kiritimati ya en el 11 y Pago Pago todavía en el 9.
  describe('BR-CORE-007: «fecha futura» se mide con el hoy de la sucursal (IT-565)', () => {
    beforeEach(() => {
      vi.useFakeTimers({ toFake: ['Date'] });
      vi.setSystemTime(new Date('2026-03-10T10:30:00Z'));
    });
    afterEach(() => vi.useRealTimers());

    async function hasta(zona: string | undefined, fecha: string) {
      const { ctl, f, el } = await abrir(['ven.devolucion.registrar']);
      responderZona(ctl, zona);
      ctl.expectOne((r) => r.url === URL).flush(pagina([]));
      await vueltas(f);
      escribir(campoPorEtiqueta(el, 'Hasta (AAAA-MM-DD)') as HTMLInputElement, fecha);
      await vueltas(f);
      return { ctl, el };
    }

    it('con el aparato atrasado, el hoy de la sucursal se consulta', async () => {
      const { ctl } = await hasta('Pacific/Kiritimati', '2026-03-11');
      const q = ctl.expectOne((r) => r.url === URL);
      expect(q.request.params.get('hasta')).toBe('2026-03-11');
      ctl.match(() => true);
    });

    it('con el aparato adelantado, el mañana de la sucursal no se consulta', async () => {
      const { ctl, el } = await hasta('Pacific/Pago_Pago', '2026-03-10');
      ctl.expectNone((r) => r.url === URL);
      expect(el.textContent).toContain('no puede ser después de hoy');
      ctl.match(() => true);
    });

    it('sin zona no se limita con la fecha del aparato: filtra el servidor', async () => {
      const { ctl } = await hasta(undefined, '2026-03-11');
      expect(ctl.expectOne((r) => r.url === URL).request.params.get('hasta')).toBe('2026-03-11');
      ctl.match(() => true);
    });
  });

  it('sin resultados lo dice', async () => {
    const { ctl, f, el } = await abrir(['ven.devolucion.registrar']);
    ctl.expectOne((r) => r.url === URL).flush(pagina([]));
    await vueltas(f);
    expect(el.textContent).toContain('No hay devoluciones con esos filtros');
    ctl.match(() => true);
  });

  it('un error del servidor se dice en su lugar y se puede reintentar', async () => {
    const { ctl, f, el } = await abrir(['ven.devolucion.registrar']);
    ctl
      .expectOne((r) => r.url === URL)
      .flush({ codigo: 'core.error' }, { status: 500, statusText: 'x' });
    await vueltas(f);
    expect(el.querySelector('[role="alert"], ui-aviso')).not.toBeNull();
    ctl.match(() => true);
  });

  it('sin ven.devolucion.registrar ni rep.ventas.consultar no consulta y avisa', async () => {
    const { ctl, el } = await abrir(['ven.venta.crear']);
    ctl.expectNone((r) => r.url === URL);
    expect(el.textContent).toContain('No tienes permiso para consultar las devoluciones');
  });

  it('con el teclado, Ver abre el detalle de esa devolución', async () => {
    const { ctl, f, el } = await abrir(['ven.devolucion.registrar']);
    ctl.expectOne((r) => r.url === URL).flush(pagina([FILA]));
    await vueltas(f);
    (el.querySelector('button[aria-label="Ver DV-000017"]') as HTMLButtonElement).click();
    await vueltas(f);
    ctl.expectOne(`${URL}/dv-1`);
    ctl.match(() => true);
  });
});

async function ir(url: string, concedidos: string[], devoluciones: boolean) {
  const ctl = configurar(routes, { banderas: { venPos: true, devoluciones } });
  const p = TestBed.inject(SesionServicio).iniciar('ana', 'secreta-123');
  ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
  await p;
  ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: permisos(...concedidos) });
  await Promise.resolve();
  const h = await RouterTestingHarness.create();
  await h.navigateByUrl(url);
  for (let i = 0; i < 4; i++) {
    await asentar(h.fixture);
    await tick();
  }
  ctl.match(() => true);
  return { url: () => TestBed.inject(Router).url, el: h.fixture.nativeElement as HTMLElement };
}

describe('Devoluciones de venta: ruta y permiso (IT-477)', () => {
  afterEach(limpiar);

  it('BR-CORE-003: /ventas/devoluciones solo se ofrece con ven.devolucion.registrar o rep.ventas.consultar', async () => {
    const sin = await ir('/ventas', ['ven.venta.crear'], true);
    expect(sin.el.textContent).not.toContain('Devoluciones');
    TestBed.resetTestingModule();
    const con = await ir('/ventas', ['ven.venta.crear', 'rep.ventas.consultar'], true);
    expect(con.el.textContent).toContain('Devoluciones');
  });

  it('por la dirección, sin permiso no se abre', async () => {
    const r = await ir('/ventas/devoluciones', ['ven.venta.crear'], true);
    expect(r.url()).not.toBe('/ventas/devoluciones');
  });

  it('con la bandera devoluciones apagada no se ofrece', async () => {
    const r = await ir('/ventas', ['ven.venta.crear', 'ven.devolucion.registrar'], false);
    expect(r.el.textContent).not.toContain('Devoluciones');
  });
});
