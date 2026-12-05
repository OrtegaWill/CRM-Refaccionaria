import type { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { SesionServicio } from '@nucleo';
import { usarPestana } from '@nucleo/comun/diario-de-envios';
import type { Pestana } from '@nucleo/comun/pestana';
import { AVISO_SIN_DIARIO } from '@nucleo/comun/operacion-con-diario';
import { DATOS_SUPERPOSICION, RefSuperposicion } from '@ui';
import {
  API,
  asentar,
  configurar,
  conSesion,
  limpiar,
  responderPermisos,
  respuestaDeInicio,
} from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { POS } from '../../pruebas/ven';
import { ABONO } from './datos-de-prueba';
import { ReversaAbono } from './reversa-abono';

const MIA: Pestana = { dueno: () => 'mia', lista: Promise.resolve(), vivaDe: async () => null };

describe('Reversa de abono sin espacio (SPEC-POS-001, DEC-196)', () => {
  let anterior: Pestana;
  beforeEach(() => {
    localStorage.clear();
    anterior = usarPestana(MIA);
  });
  afterEach(() => {
    vi.restoreAllMocks();
    usarPestana(anterior);
    limpiar();
  });

  it('CP-POS-56: sin poder escribir el diario no sale el dinero de la reversa', async () => {
    const ctl = configurar([], { banderas: { venPos: true, fin: true } }, [
      { provide: DATOS_SUPERPOSICION, useValue: { abono: ABONO } },
      { provide: RefSuperposicion, useValue: { cerrar: () => undefined } },
    ]);
    await conSesion(ctl, permisos('pos.cobro.registrar'));
    const f = TestBed.createComponent(ReversaAbono);
    f.detectChanges();
    await asentar(f);
    ctl
      .expectOne((r) => r.url === `${POS}/reembolsos/pagos-reembolsables`)
      .flush({
        pagos: [{ pagoId: 'pg-1', formaPagoId: 'EFE', reembolsable: 400, referencia: null }],
        turnoActual: { abierto: true, deDiaAnterior: false },
      });
    ctl.expectOne((r) => r.url === `${API}/core/catalogos/motivos`).flush(pagina([], 200));
    await asentar(f);
    const escribirDeVerdad = Storage.prototype.setItem;
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(function (this: Storage, k, v) {
      if (k.startsWith('pestana.')) return escribirDeVerdad.call(this, k, v);
      throw new DOMException('lleno', 'QuotaExceededError');
    });
    const c = f.componentInstance as unknown as {
      motivoId: { set(v: string): void };
      error: () => { mensaje: string } | null;
      revertir(e: Event): Promise<void>;
    };
    c.motivoId.set('mo-1');
    void c.revertir(new Event('submit'));
    await asentar(f);
    ctl.expectNone(`${POS}/reembolsos`);
    expect(c.error()?.mensaje).toBe(AVISO_SIN_DIARIO);
  });
});

/** Termina la sesión de quien estaba (como lo ve la pantalla, aunque siga viva). */
async function saleLaSesion() {
  TestBed.inject(SesionServicio).cerrarLocal('usuario');
  TestBed.tick();
  await new Promise((r) => setTimeout(r));
}

async function entraBeto(ctl: HttpTestingController) {
  const alta = TestBed.inject(SesionServicio).iniciar('beto', 'secreta-123');
  ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio(2));
  await alta;
  responderPermisos(ctl, permisos('pos.cobro.registrar'));
  await new Promise((r) => setTimeout(r));
}

describe('Reversa de abono descartada (IT-185; SPEC-FIN-001 §5.1)', () => {
  let anterior: Pestana;
  beforeEach(() => {
    localStorage.clear();
    anterior = usarPestana(MIA);
  });
  afterEach(() => {
    vi.useRealTimers();
    usarPestana(anterior);
    limpiar();
    localStorage.clear();
  });

  interface Interno {
    motivoId: { set(v: string): void };
    respuesta: unknown;
    revertir(e: Event): Promise<void>;
  }

  async function enviada() {
    const ctl = configurar([], { banderas: { venPos: true, fin: true } }, [
      { provide: DATOS_SUPERPOSICION, useValue: { abono: ABONO } },
      { provide: RefSuperposicion, useValue: { cerrar: () => undefined } },
    ]);
    await conSesion(ctl, permisos('pos.cobro.registrar'));
    const f = TestBed.createComponent(ReversaAbono);
    f.detectChanges();
    await asentar(f);
    ctl
      .expectOne((r) => r.url === `${POS}/reembolsos/pagos-reembolsables`)
      .flush({
        pagos: [{ pagoId: 'pg-1', formaPagoId: 'EFE', reembolsable: 400, referencia: null }],
        turnoActual: { abierto: true, deDiaAnterior: false },
      });
    ctl.expectOne((r) => r.url === `${API}/core/catalogos/motivos`).flush(pagina([], 200));
    await asentar(f);
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval', 'Date'] });
    const c = f.componentInstance as unknown as Interno;
    c.motivoId.set('mo-1');
    void c.revertir(new Event('submit'));
    await asentar(f);
    return { ctl, f, c, q: ctl.expectOne(`${POS}/reembolsos`) };
  }
  const latido = () =>
    (JSON.parse(localStorage.getItem('pos.diario-de-cobros') ?? '[]') as { latido?: number }[])[0]
      ?.latido;

  it('SPEC-POS-001, IT-185: al destruirse con la respuesta perdida no queda latido', async () => {
    const m = await enviada();
    m.q.error(new ProgressEvent('error'));
    await asentar(m.f);
    m.f.destroy();
    const antes = latido();
    expect(antes).toBeDefined();
    await vi.advanceTimersByTimeAsync(60_000);
    expect(latido()).toBe(antes);
  });

  for (const caso of ['destruida', 'con otra sesión'] as const) {
    it(`SPEC-POS-001, IT-185: la respuesta que llega ${caso} no se guarda`, async () => {
      const m = await enviada();
      if (caso === 'destruida') m.f.destroy();
      else await saleLaSesion();
      m.q.flush({
        resultado: { documentosReabiertos: [{ documentoPorCobrarId: 'dc-1', saldo: 400 }] },
      });
      await new Promise((r) => setTimeout(r, 30));
      expect(m.c.respuesta).toBeNull();
    });
  }

  it('SPEC-POS-001, IT-185: lo respondido antes de cambiar la sesión se olvida', async () => {
    const m = await enviada();
    m.q.flush({ resultado: { documentosReabiertos: [] } });
    await asentar(m.f);
    expect(m.c.respuesta).not.toBeNull();
    await saleLaSesion();
    expect(m.c.respuesta).toBeNull();
  });

  it('SPEC-POS-001, IT-192: la reversa de la persona siguiente lleva otra operación y otros pagos', async () => {
    const m = await enviada();
    m.q.error(new ProgressEvent('error'));
    await asentar(m.f);
    await saleLaSesion();
    await entraBeto(m.ctl);
    await asentar(m.f);
    m.c.motivoId.set('mo-1');
    void m.c.revertir(new Event('submit'));
    await asentar(m.f);
    interface Cuerpo {
      operacionId: string;
      reembolsos: { pagoId: string }[];
    }
    const a = m.q.request.body as Cuerpo;
    const q = m.ctl.expectOne(`${POS}/reembolsos`);
    const b = q.request.body as Cuerpo;
    expect(b.operacionId).not.toBe(a.operacionId);
    expect(b.reembolsos[0]?.pagoId).not.toBe(a.reembolsos[0]?.pagoId);
    // La anotación de quien envió primero sigue a su nombre.
    const diario = JSON.parse(localStorage.getItem('pos.diario-de-cobros') ?? '[]') as {
      usuarioId: string;
      documentoId: string;
    }[];
    expect(diario.map((e) => [e.usuarioId, e.documentoId])).toEqual([
      ['ana', a.operacionId],
      ['beto', b.operacionId],
    ]);
    m.ctl.match(() => true);
  });

  /** La sonda de la clave (H8, DEC-214): POST sin cuerpo a la ruta del envío original. */
  const esSonda = (url: string) => (r: { url: string; method: string; body: unknown }) =>
    r.url === url && r.method === 'POST' && r.body === null;

  it('DEC-214 C4, SPEC-CORE-002 §5.1: la reversa con la respuesta perdida queda anotada con la ruta de /pos/reembolsos', async () => {
    const m = await enviada();
    m.q.error(new ProgressEvent('error'));
    await asentar(m.f);
    const diario = JSON.parse(localStorage.getItem('pos.diario-de-cobros') ?? '[]') as {
      ruta?: string;
    }[];
    expect(diario.map((e) => e.ruta)).toEqual(['reembolso']);
    m.ctl.match(() => true);
  });

  it('DEC-214 R5 y C4: tras un 404 de la consulta, la sonda va a /pos/reembolsos (no a /pos/cobros) con la misma clave', async () => {
    const m = await enviada();
    const clave = m.q.request.headers.get('Idempotency-Key');
    const pagoId = (m.q.request.body as { reembolsos: { pagoId: string }[] }).reembolsos[0].pagoId;
    m.q.error(new ProgressEvent('error'));
    await asentar(m.f);
    const ctlCobro = (m.c as unknown as { controlador: { consultar(): Promise<void> } })
      .controlador;
    const consulta = ctlCobro.consultar();
    await asentar(m.f);
    m.ctl.expectOne(`${POS}/pagos/${pagoId}`).flush({}, { status: 404, statusText: 'x' });
    await asentar(m.f);
    m.ctl.expectNone(esSonda(`${POS}/cobros`));
    const sonda = m.ctl.expectOne(esSonda(`${POS}/reembolsos`));
    expect(clave).toBeTruthy();
    expect(sonda.request.headers.get('Idempotency-Key')).toBe(clave);
    sonda.flush(
      { codigo: 'core.peticion_mal_formada', mensaje: 'x' },
      { status: 400, statusText: 'Bad Request' },
    );
    await consulta;
    await asentar(m.f);
    expect(localStorage.getItem('pos.diario-de-cobros') ?? '[]').toBe('[]');
    m.ctl.match(() => true);
  });
});
