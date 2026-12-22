import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { AltaDePcServicio } from './alta-de-pc.servicio';
import { interceptorDelPortal } from './portal.interceptor';
import { SesionDelPortal } from './sesion-del-portal';

const P = '/api/v1/portal';

/** Literales propios del contrato de la ficha IT-697 (L4): nunca las constantes del código. */
const emitido = {
  dispositivoId: 'pc-ficticia-9',
  codigo: 'ALTA-FICTICIA-0001',
  venceEn: '2026-12-15T16:15:00Z',
  orden: {
    id: 'o-alta-1',
    sucursalId: 'suc-1',
    tipo: 'altaPc',
    estado: 'pendiente',
    venceEn: '2026-12-15T16:15:00Z',
  },
};

function preparar() {
  TestBed.configureTestingModule({
    providers: [
      provideHttpClient(withInterceptors([interceptorDelPortal])),
      provideHttpClientTesting(),
    ],
  });
  const sesion = TestBed.inject(SesionDelPortal);
  sesion.entro('marca-uno');
  sesion.completo('marca-dos');
  return {
    servicio: TestBed.inject(AltaDePcServicio),
    ctl: TestBed.inject(HttpTestingController),
    sesion,
  };
}

const pausa = () => new Promise((r) => setTimeout(r));

describe('AltaDePcServicio (IT-697; contrato SPEC-SYN-003 §6)', () => {
  afterEach(() => TestBed.inject(HttpTestingController).verify());

  it('alta: ruta, cuerpo exacto `{nombre, tipo}` e `Idempotency-Key`; 202 con el código', async () => {
    const { servicio, ctl } = preparar();
    const p = servicio.alta('suc-1', { nombre: 'Caja tres', tipo: 'caja' }, 'clave-ficticia-1');
    const req = ctl.expectOne({ method: 'POST', url: `${P}/sucursales/suc-1/pcs` });
    expect(req.request.body).toEqual({ nombre: 'Caja tres', tipo: 'caja' });
    expect(req.request.headers.get('Idempotency-Key')).toBe('clave-ficticia-1');
    expect(req.request.headers.get('X-Marca-Portal')).toBe('marca-dos');
    req.flush(emitido, { status: 202, statusText: 'Accepted' });
    expect(await p).toEqual({ ok: true, valor: emitido });
  });

  it('segundo factor repetido: se reenvía con la MISMA clave (mutación 3, D1)', async () => {
    const { servicio, ctl, sesion } = preparar();
    const p = servicio.alta('suc-1', { nombre: 'Caja tres', tipo: 'caja' }, 'clave-ficticia-2');
    ctl
      .expectOne(`${P}/sucursales/suc-1/pcs`)
      .flush({ codigo: 'portal.sesion.confirmar' }, { status: 403, statusText: 'x' });
    await pausa();
    sesion.completo('marca-tres');
    await pausa();
    const otra = ctl.expectOne(`${P}/sucursales/suc-1/pcs`);
    expect(otra.request.headers.get('Idempotency-Key')).toBe('clave-ficticia-2');
    expect(otra.request.headers.get('X-Marca-Portal')).toBe('marca-tres');
    otra.flush(emitido, { status: 202, statusText: 'Accepted' });
    expect((await p).ok).toBe(true);
  });

  it('409 `syn.pc.alta_repetida`: solo `dispositivoId`, nunca un código (mutación 5)', async () => {
    const { servicio, ctl } = preparar();
    const p = servicio.alta('suc-1', { nombre: 'Caja tres', tipo: 'caja' }, 'clave-ficticia-3');
    ctl.expectOne(`${P}/sucursales/suc-1/pcs`).flush(
      {
        codigo: 'syn.pc.alta_repetida',
        mensaje: 'Repetida.',
        dispositivoId: 'pc-ficticia-9',
        codigoAlta: 'NO-DEBE-SALIR-77',
      },
      { status: 409, statusText: 'Conflict' },
    );
    const r = await p;
    expect(r.ok).toBe(false);
    if (r.ok) return;
    expect(r.error.codigo).toBe('syn.pc.alta_repetida');
    expect(r.error.dispositivoId).toBe('pc-ficticia-9');
    expect(JSON.stringify(r.error)).not.toContain('NO-DEBE-SALIR-77');
  });

  it('422 por campo; otro código sin clave; estado y altas pendientes', async () => {
    const { servicio, ctl } = preparar();
    const p = servicio.alta('suc-1', { nombre: 'Caja', tipo: 'caja' }, 'clave-ficticia-4');
    ctl.expectOne(`${P}/sucursales/suc-1/pcs`).flush(
      {
        codigo: 'syn.dispositivo.nombre_repetido',
        mensaje: 'x',
        detalle: [{ campo: 'nombre', mensaje: 'Nombre repetido en la sucursal.' }],
      },
      { status: 422, statusText: 'x' },
    );
    const r = await p;
    expect(!r.ok && r.error.campos).toEqual({ nombre: 'Nombre repetido en la sucursal.' });

    const o = servicio.otroCodigo('pc-ficticia-9');
    const req = ctl.expectOne({ method: 'POST', url: `${P}/pcs/pc-ficticia-9/codigo` });
    expect(req.request.body).toEqual({});
    req.flush(emitido, { status: 202, statusText: 'Accepted' });
    expect((await o).ok).toBe(true);

    const e = servicio.estadoDeSucursal('suc-1');
    ctl.expectOne(`${P}/sucursales/estado`).flush({
      elementos: [
        { sucursalId: 'suc-2', estado: 'alDia' },
        { sucursalId: 'suc-1', estado: 'sinConexion' },
      ],
    });
    expect(await e).toEqual({ ok: true, valor: 'sinConexion' });

    const a = servicio.altasPendientes('suc-1');
    const lista = ctl.expectOne((x) => x.url === `${P}/ordenes`);
    expect(lista.request.params.get('sucursalId')).toBe('suc-1');
    expect(lista.request.params.get('estado')).toBe('pendiente');
    lista.flush({
      elementos: [
        { id: 'o-1', tipo: 'altaPc', cuerpo: { nombre: 'Caja tres', tipo: 'caja' } },
        { id: 'o-2', tipo: 'suspenderPc', cuerpo: {} },
      ],
    });
    const altas = await a;
    expect(altas.ok && altas.valor.map((x) => x.id)).toEqual(['o-1']);
  });

  it('M1 (IT-697): el código del 202 no llega a almacenamiento, historial ni consola (mutación 1a)', async () => {
    const CODIGO = 'K7Q2-9XPL';
    const espias = [
      vi.spyOn(Storage.prototype, 'setItem'),
      vi.spyOn(history, 'pushState'),
      vi.spyOn(history, 'replaceState'),
      vi.spyOn(console, 'log'),
      vi.spyOn(console, 'info'),
      vi.spyOn(console, 'debug'),
    ];
    const { servicio, ctl } = preparar();
    const p = servicio.alta('suc-1', { nombre: 'Caja tres', tipo: 'caja' }, 'clave-ficticia-5');
    ctl
      .expectOne({ method: 'POST', url: `${P}/sucursales/suc-1/pcs` })
      .flush({ ...emitido, codigo: CODIGO }, { status: 202, statusText: 'Accepted' });
    expect((await p).ok).toBe(true);
    const o = servicio.otroCodigo('pc-ficticia-9');
    ctl
      .expectOne({ method: 'POST', url: `${P}/pcs/pc-ficticia-9/codigo` })
      .flush({ ...emitido, codigo: CODIGO }, { status: 202, statusText: 'Accepted' });
    expect((await o).ok).toBe(true);
    expect(JSON.stringify({ ...localStorage })).not.toContain(CODIGO);
    expect(JSON.stringify({ ...sessionStorage })).not.toContain(CODIGO);
    expect(location.href).not.toContain(CODIGO);
    for (const espia of espias)
      for (const llamada of espia.mock.calls) expect(JSON.stringify(llamada)).not.toContain(CODIGO);
    espias.forEach((e) => e.mockRestore());
  });
});
