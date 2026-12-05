import { HttpClient } from '@angular/common/http';
import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import {
  DecisionDeAutorizacion,
  MAXIMO_DE_RONDAS,
  PRESENTADOR_DE_AUTORIZACION,
  PresentadorDeAutorizacion,
  SolicitudDeAutorizacion,
} from '@nucleo';
import {
  AutorizacionesRecordadas,
  MAXIMO_DE_RECORDADAS,
} from '@nucleo/autorizacion/autorizaciones-recordadas';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { IntentoLogico } from '@nucleo/idempotencia/idempotencia';
import { leerSonda, sondarClave } from '@nucleo/comun/sonda-de-clave';
import { NotificacionServicio } from '@ui';
import { API, configurar, limpiar } from '../../pruebas/aplicacion';

const RUTA = `${API}/ventas/descuentos`;
const SOLICITUD: SolicitudDeAutorizacion = {
  tipo: 'requiere-autorizacion',
  solicitudId: 'sol-1',
  accion: 'ven.descuento.autorizar',
  motivoRequerido: true,
  valorSolicitado: 10,
  limiteUsuario: 5,
};
const R428 = { status: 428, statusText: 'Precondition Required' };

function presentador(decisiones: DecisionDeAutorizacion[], volver = true) {
  const abiertas: SolicitudDeAutorizacion[] = [];
  let ofrecido = 0;
  const p: PresentadorDeAutorizacion = {
    abrirDialogo: async (s) => (abiertas.push(s), decisiones.shift() ?? { decision: 'cancelada' }),
    ofrecerVolverAPedir: async () => (ofrecido++, volver),
  };
  return { p, abiertas, ofrecido: () => ofrecido };
}

function montar(encendida: boolean, p: PresentadorDeAutorizacion) {
  const ctl = configurar([], { banderas: { core002: encendida } }, [
    { provide: PRESENTADOR_DE_AUTORIZACION, useValue: p },
  ]);
  return { ctl, http: TestBed.inject(HttpClient) };
}

const espera = () => new Promise<void>((r) => setTimeout(r, 0));
async function siguiente(ctl: HttpTestingController) {
  for (let i = 0; i < 50; i++) {
    const m = ctl.match(RUTA);
    if (m.length) return m[0];
    await espera();
  }
  throw new Error('no llegó la petición');
}

describe('Interceptor del 428 (IT-020, criterio 2; SPEC-CORE-002 §5.1, §6.1)', () => {
  afterEach(limpiar);

  it('AC-CORE-04: autoriza aquí y reenvía con autorizacionId y la MISMA Idempotency-Key', async () => {
    const { p, abiertas } = presentador([{ decision: 'autorizada', autorizacionId: 'aut-1' }]);
    const { ctl, http } = montar(true, p);
    const resultado = firstValueFrom(
      http.post(RUTA, { lineaId: 'l1' }, { headers: { 'Idempotency-Key': 'clave-fija' } }),
    );
    const primera = await siguiente(ctl);
    expect(primera.request.body).toEqual({ lineaId: 'l1' });
    primera.flush(SOLICITUD, R428);
    const segunda = await siguiente(ctl);
    expect(segunda.request.body).toEqual({ lineaId: 'l1', autorizacionId: 'aut-1' });
    expect(segunda.request.headers.get('Idempotency-Key')).toBe('clave-fija');
    segunda.flush({ ok: true });
    expect(await resultado).toEqual({ ok: true });
    expect(abiertas).toEqual([SOLICITUD]);
  });

  it('sin Idempotency-Key en el original, el reenvío lleva una y es estable', async () => {
    const { p } = presentador([
      { decision: 'autorizada', autorizacionId: 'a1' },
      { decision: 'autorizada', autorizacionId: 'a2' },
    ]);
    const { ctl, http } = montar(true, p);
    const r = firstValueFrom(http.post(RUTA, {}));
    (await siguiente(ctl)).flush(SOLICITUD, R428);
    const segunda = await siguiente(ctl);
    const clave = segunda.request.headers.get('Idempotency-Key');
    expect(clave).toBeTruthy();
    segunda.flush(SOLICITUD, R428);
    const tercera = await siguiente(ctl);
    expect(tercera.request.body).toEqual({ autorizacionId: 'a2' });
    tercera.flush({});
    await r;
  });

  it('esperar a otra persona: el 428 llega a quien llamó y se avisa que quedó pendiente', async () => {
    const { p } = presentador([{ decision: 'pendiente' }]);
    const { ctl, http } = montar(true, p);
    const avisos: string[] = [];
    vi.spyOn(TestBed.inject(NotificacionServicio), 'mostrar').mockImplementation((m: string) => {
      avisos.push(m);
      return undefined as never;
    });
    const r = firstValueFrom(http.post(RUTA, {})).catch((e) => e);
    (await siguiente(ctl)).flush(SOLICITUD, R428);
    const e = await r;
    expect(e.status).toBe(428);
    expect(avisos).toHaveLength(1);
    expect(avisos[0]).toBe(
      'La solicitud quedó pendiente. Cuando otra persona la autorice, vuelve a guardar con los mismos datos y la operación termina.',
    );
  });

  it('IT-029 C2: tras esperar, repetir con los mismos datos viaja SIN autorizacionId y termina', async () => {
    const { p, abiertas } = presentador([{ decision: 'pendiente' }]);
    const { ctl, http } = montar(true, p);
    const primero = firstValueFrom(http.post(RUTA, { precio: 10 })).catch((e) => e);
    (await siguiente(ctl)).flush(SOLICITUD, R428);
    expect((await primero).status).toBe(428);
    // Otra persona la autorizó; la misma persona repite: el servidor usa esa autorización y no vuelve a pedir.
    const repetido = firstValueFrom(http.post(RUTA, { precio: 10 }));
    const q = await siguiente(ctl);
    expect(q.request.body).toEqual({ precio: 10 });
    q.flush({ ok: true });
    expect(await repetido).toEqual({ ok: true });
    expect(abiertas).toHaveLength(1);
  });

  it('IT-029 C2: repetir tras «Esperar a otra persona» manda una Idempotency-Key NUEVA y el mismo cuerpo', async () => {
    const { p } = presentador([{ decision: 'pendiente' }]);
    const { ctl, http } = montar(true, p);
    const intento = new IntentoLogico();
    const cuerpo = { precio: 10 };
    const enviar = () =>
      intento.ejecutar(cuerpo, (clave) =>
        firstValueFrom(http.post(RUTA, cuerpo, { headers: { 'Idempotency-Key': clave } })).then(
          () => ({ ok: true as const }),
          (e: { status: number }) => ({
            ok: false as const,
            error: { clase: e.status === 428 ? 'autorizacion' : 'servidor' },
          }),
        ),
      );
    const primero = enviar();
    const q1 = await siguiente(ctl);
    const clave1 = q1.request.headers.get('Idempotency-Key');
    q1.flush(SOLICITUD, R428);
    expect((await primero).ok).toBe(false);
    const segundo = enviar();
    const q2 = await siguiente(ctl);
    expect(q2.request.headers.get('Idempotency-Key')).toBeTruthy();
    expect(q2.request.headers.get('Idempotency-Key')).not.toBe(clave1);
    expect(q2.request.body).toEqual(cuerpo);
    q2.flush({ ok: true });
    expect((await segundo).ok).toBe(true);
  });

  it('cancelar: el 428 llega a quien llamó y no se reenvía nada', async () => {
    const { p } = presentador([{ decision: 'cancelada' }]);
    const { ctl, http } = montar(true, p);
    const r = firstValueFrom(http.post(RUTA, {})).catch((e) => e);
    (await siguiente(ctl)).flush(SOLICITUD, R428);
    expect((await r).status).toBe(428);
    ctl.expectNone(RUTA);
  });

  it('422 no_valida en el reenvío: ofrece volver a pedir y repite la operación original', async () => {
    const { p, ofrecido } = presentador([
      { decision: 'autorizada', autorizacionId: 'a1' },
      { decision: 'autorizada', autorizacionId: 'a2' },
    ]);
    const { ctl, http } = montar(true, p);
    const r = firstValueFrom(
      http.post(RUTA, { x: 1 }, { headers: { 'Idempotency-Key': 'K-ORIGINAL' } }),
    );
    const primera = await siguiente(ctl);
    expect(primera.request.headers.get('Idempotency-Key')).toBe('K-ORIGINAL');
    primera.flush(SOLICITUD, R428);
    const reenvio = await siguiente(ctl);
    expect(reenvio.request.headers.get('Idempotency-Key')).toBe('K-ORIGINAL');
    reenvio.flush(
      { tipo: 'regla-negocio', codigo: 'core.autorizacion.no_valida' },
      { status: 422, statusText: 'x' },
    );
    const otra = await siguiente(ctl);
    expect(ofrecido()).toBe(1);
    // Volver a pedir es una operación nueva: clave NUEVA, distinta de la original.
    const claveNueva = otra.request.headers.get('Idempotency-Key');
    expect(claveNueva).toBeTruthy();
    expect(claveNueva).not.toBe('K-ORIGINAL');
    // Vuelve a pedir: la petición es la original, sin autorizacionId.
    expect(otra.request.body).toEqual({ x: 1 });
    otra.flush(SOLICITUD, R428);
    const ultima = await siguiente(ctl);
    expect(ultima.request.body).toEqual({ x: 1, autorizacionId: 'a2' });
    expect(ultima.request.headers.get('Idempotency-Key')).toBe(claveNueva);
    ultima.flush({ listo: true });
    expect(await r).toEqual({ listo: true });
  });

  it('422 no_valida y la persona no quiere volver a pedir: el 422 llega a quien llamó', async () => {
    const { p } = presentador([{ decision: 'autorizada', autorizacionId: 'a1' }], false);
    const { ctl, http } = montar(true, p);
    const r = firstValueFrom(http.post(RUTA, {})).catch((e) => e);
    (await siguiente(ctl)).flush(SOLICITUD, R428);
    (await siguiente(ctl)).flush(
      { codigo: 'core.autorizacion.no_valida' },
      { status: 422, statusText: 'x' },
    );
    expect((await r).status).toBe(422);
  });

  it('un 428 nuevo (venció) vuelve a abrir el diálogo, con tope de rondas', async () => {
    const decisiones: DecisionDeAutorizacion[] = Array.from({ length: 10 }, (_, i) => ({
      decision: 'autorizada',
      autorizacionId: `a${i}`,
    }));
    const { p, abiertas } = presentador(decisiones);
    const { ctl, http } = montar(true, p);
    const r = firstValueFrom(http.post(RUTA, {})).catch((e) => e);
    for (let i = 0; i <= MAXIMO_DE_RONDAS; i++) (await siguiente(ctl)).flush(SOLICITUD, R428);
    expect((await r).status).toBe(428);
    expect(abiertas).toHaveLength(MAXIMO_DE_RONDAS);
  });

  it('DEC-137: una venta con los cinco tipos de excepción (descuento, precio, margen, crédito y sin existencia) pide cinco autorizaciones y no más', async () => {
    const decisiones: DecisionDeAutorizacion[] = Array.from({ length: 10 }, (_, i) => ({
      decision: 'autorizada',
      autorizacionId: `a${i}`,
    }));
    const { p, abiertas } = presentador(decisiones);
    const { ctl, http } = montar(true, p);
    const r = firstValueFrom(http.post(RUTA, {})).catch((e) => e);
    for (let i = 0; i < 5; i++) (await siguiente(ctl)).flush(SOLICITUD, R428);
    (await siguiente(ctl)).flush({ ok: true });
    expect((await r).ok).toBe(true);
    expect(abiertas).toHaveLength(5);
  });

  it('DEC-137: una sexta solicitud ya no abre otro diálogo', async () => {
    const decisiones: DecisionDeAutorizacion[] = Array.from({ length: 10 }, (_, i) => ({
      decision: 'autorizada',
      autorizacionId: `a${i}`,
    }));
    const { p, abiertas } = presentador(decisiones);
    const { ctl, http } = montar(true, p);
    const r = firstValueFrom(http.post(RUTA, {})).catch((e) => e);
    for (let i = 0; i < 6; i++) (await siguiente(ctl)).flush(SOLICITUD, R428);
    expect((await r).status).toBe(428);
    expect(abiertas).toHaveLength(5);
  });

  it('un cuerpo multiparte recibe autorizacionId como campo', async () => {
    const { p } = presentador([{ decision: 'autorizada', autorizacionId: 'a1' }]);
    const { ctl, http } = montar(true, p);
    const f = new FormData();
    f.append('entidad', 'x');
    const r = firstValueFrom(http.post(RUTA, f));
    (await siguiente(ctl)).flush(SOLICITUD, R428);
    const segunda = await siguiente(ctl);
    const cuerpo = segunda.request.body as FormData;
    expect(cuerpo.get('autorizacionId')).toBe('a1');
    expect(cuerpo.get('entidad')).toBe('x');
    segunda.flush({});
    await r;
  });

  it('criterio 8: con la bandera apagada no toca nada y el diálogo nunca se abre', async () => {
    const { p, abiertas } = presentador([{ decision: 'autorizada', autorizacionId: 'a1' }]);
    const { ctl, http } = montar(false, p);
    const r = firstValueFrom(http.post(RUTA, {})).catch((e) => e);
    (await siguiente(ctl)).flush(SOLICITUD, R428);
    expect((await r).status).toBe(428);
    expect(abiertas).toHaveLength(0);
    ctl.expectNone(RUTA);
  });

  it('aprobar y rechazar no piden autorización (no hay ciclo) y otro destino queda intacto', async () => {
    const { p, abiertas } = presentador([]);
    const { ctl, http } = montar(true, p);
    const a = firstValueFrom(http.post(`${API}/core/autorizaciones/x/aprobar`, {})).catch((e) => e);
    ctl.expectOne(`${API}/core/autorizaciones/x/aprobar`).flush(SOLICITUD, R428);
    expect((await a).status).toBe(428);
    const b = firstValueFrom(http.post('https://otro.example/api', {})).catch((e) => e);
    ctl.expectOne('https://otro.example/api').flush(SOLICITUD, R428);
    expect((await b).status).toBe(428);
    expect(abiertas).toHaveLength(0);
  });
});

describe('Autorización recordada por clave de idempotencia (IT-052; SPEC-CORE-002 §6.1, BR-CORE-004)', () => {
  afterEach(limpiar);
  const NO_VALIDA = { tipo: 'regla-negocio', codigo: 'core.autorizacion.no_valida' };
  const R422 = { status: 422, statusText: 'x' };
  const CORTE = { status: 0, statusText: 'Unknown Error' };

  function montarConSesion(decisiones: DecisionDeAutorizacion[], volver = true) {
    const usuario = signal<string | null>('ana');
    const pr = presentador(decisiones, volver);
    const { ctl, http } = montar(true, pr.p);
    Object.defineProperty(TestBed.inject(SesionServicio), 'usuario', { value: usuario });
    return { ctl, http, usuario, ...pr, memoria: TestBed.inject(AutorizacionesRecordadas) };
  }

  /** Autoriza una operación cuyo reenvío se pierde por un corte de red: queda recordada bajo `clave`. */
  async function conRespuestaPerdida(
    h: ReturnType<typeof montarConSesion>,
    clave: string,
    cuerpo: object = { lineaId: 'l1' },
  ) {
    const r = firstValueFrom(
      h.http.post(RUTA, cuerpo, { headers: { 'Idempotency-Key': clave } }),
    ).catch((e) => e);
    (await siguiente(h.ctl)).flush(SOLICITUD, R428);
    (await siguiente(h.ctl)).error(new ProgressEvent('error'), CORTE);
    expect((await r).status).toBe(0);
  }

  it('BR-CORE-004: el reintento con la misma clave lleva la misma autorización y no abre otro diálogo', async () => {
    const h = montarConSesion([{ decision: 'autorizada', autorizacionId: 'aut-9' }]);
    await conRespuestaPerdida(h, 'K-1');
    const reintento = firstValueFrom(
      h.http.post(RUTA, { lineaId: 'l1' }, { headers: { 'Idempotency-Key': 'K-1' } }),
    );
    const q = await siguiente(h.ctl);
    expect(q.request.body).toEqual({ lineaId: 'l1', autorizacionId: 'aut-9' });
    expect(q.request.headers.get('Idempotency-Key')).toBe('K-1');
    q.flush({ ok: true });
    expect(await reintento).toEqual({ ok: true });
    expect(h.abiertas).toHaveLength(1);
    // Terminada la operación, la clave ya no necesita su autorización.
    expect(h.memoria.cantidad).toBe(0);
  });

  it('otra clave no hereda la autorización', async () => {
    const h = montarConSesion([{ decision: 'autorizada', autorizacionId: 'aut-9' }]);
    await conRespuestaPerdida(h, 'K-1');
    const otra = firstValueFrom(
      h.http.post(RUTA, { lineaId: 'l1' }, { headers: { 'Idempotency-Key': 'K-2' } }),
    ).catch((e) => e);
    const q = await siguiente(h.ctl);
    expect(q.request.body).toEqual({ lineaId: 'l1' });
    q.flush({ ok: true });
    await otra;
  });

  it('la misma clave en otra operación (otra ruta) no hereda la autorización', async () => {
    const h = montarConSesion([{ decision: 'autorizada', autorizacionId: 'aut-9' }]);
    await conRespuestaPerdida(h, 'K-1');
    const otra = firstValueFrom(
      h.http.post(
        `${API}/ventas/precios`,
        { lineaId: 'l1' },
        { headers: { 'Idempotency-Key': 'K-1' } },
      ),
    );
    const q = h.ctl.expectOne(`${API}/ventas/precios`);
    expect(q.request.body).toEqual({ lineaId: 'l1' });
    q.flush({ ok: true });
    await otra;
  });

  for (const [titulo, despues] of [
    ['entra otra persona', 'luis'],
    ['se cierra la sesión', null],
  ] as const)
    it(`${titulo}: la autorización recordada se olvida`, async () => {
      const h = montarConSesion([{ decision: 'autorizada', autorizacionId: 'aut-9' }]);
      await conRespuestaPerdida(h, 'K-1');
      expect(h.memoria.cantidad).toBe(1);
      h.usuario.set(despues);
      const reintento = firstValueFrom(
        h.http.post(RUTA, { lineaId: 'l1' }, { headers: { 'Idempotency-Key': 'K-1' } }),
      ).catch((e) => e);
      const q = await siguiente(h.ctl);
      expect(q.request.body).toEqual({ lineaId: 'l1' });
      expect(h.memoria.cantidad).toBe(0);
      q.flush({ ok: true });
      await reintento;
    });

  it('la memoria está acotada: la más vieja sale primero', () => {
    const h = montarConSesion([]);
    for (let i = 0; i < MAXIMO_DE_RECORDADAS + 5; i++)
      h.memoria.recordar(`K-${i}`, 'POST', RUTA, `aut-${i}`);
    expect(h.memoria.cantidad).toBe(MAXIMO_DE_RECORDADAS);
    expect(h.memoria.de('K-0', 'POST', RUTA)).toBeUndefined();
    expect(h.memoria.de(`K-${MAXIMO_DE_RECORDADAS + 4}`, 'POST', RUTA)).toBe(
      `aut-${MAXIMO_DE_RECORDADAS + 4}`,
    );
  });

  it('BR-CORE-004: la recordada ya no vale (422): se puede volver a pedir, con clave nueva y sin atorarse', async () => {
    const h = montarConSesion([
      { decision: 'autorizada', autorizacionId: 'aut-9' },
      { decision: 'autorizada', autorizacionId: 'aut-10' },
    ]);
    await conRespuestaPerdida(h, 'K-1');
    const reintento = firstValueFrom(
      h.http.post(RUTA, { lineaId: 'l1' }, { headers: { 'Idempotency-Key': 'K-1' } }),
    );
    const viejo = await siguiente(h.ctl);
    expect(viejo.request.body).toEqual({ lineaId: 'l1', autorizacionId: 'aut-9' });
    viejo.flush(NO_VALIDA, R422);
    const otra = await siguiente(h.ctl);
    expect(h.ofrecido()).toBe(1);
    const nueva = otra.request.headers.get('Idempotency-Key');
    expect(nueva).toBeTruthy();
    expect(nueva).not.toBe('K-1');
    // Sin la autorización vieja: la operación original, pidiendo de nuevo.
    expect(otra.request.body).toEqual({ lineaId: 'l1' });
    otra.flush(SOLICITUD, R428);
    const ultima = await siguiente(h.ctl);
    expect(ultima.request.body).toEqual({ lineaId: 'l1', autorizacionId: 'aut-10' });
    expect(ultima.request.headers.get('Idempotency-Key')).toBe(nueva);
    ultima.flush({ listo: true });
    expect(await reintento).toEqual({ listo: true });
    expect(h.memoria.cantidad).toBe(0);
  });

  it('la recordada ya no vale y la persona no quiere volver a pedir: el 422 llega y la autorización se olvida', async () => {
    const h = montarConSesion([{ decision: 'autorizada', autorizacionId: 'aut-9' }], false);
    await conRespuestaPerdida(h, 'K-1');
    const reintento = firstValueFrom(
      h.http.post(RUTA, { lineaId: 'l1' }, { headers: { 'Idempotency-Key': 'K-1' } }),
    ).catch((e) => e);
    (await siguiente(h.ctl)).flush(NO_VALIDA, R422);
    expect((await reintento).status).toBe(422);
    expect(h.memoria.cantidad).toBe(0);
    h.ctl.expectNone(RUTA);
  });

  const REEMBOLSOS = `${API}/pos/reembolsos`;
  async function reembolso(ctl: HttpTestingController) {
    for (let i = 0; i < 50; i++) {
      const m = ctl.match(REEMBOLSOS);
      if (m.length) return m[0];
      await espera();
    }
    throw new Error('no llegó la petición');
  }

  /** Un reembolso autorizado cuyo reenvío se pierde: la autorización queda recordada bajo `K-S`. */
  async function reembolsoSinRespuesta(h: ReturnType<typeof montarConSesion>) {
    const r = firstValueFrom(
      h.http.post(REEMBOLSOS, { importe: '10.00' }, { headers: { 'Idempotency-Key': 'K-S' } }),
    ).catch((e) => e);
    (await reembolso(h.ctl)).flush(SOLICITUD, R428);
    (await reembolso(h.ctl)).error(new ProgressEvent('error'), CORTE);
    expect((await r).status).toBe(0);
  }

  const reenviar = (h: ReturnType<typeof montarConSesion>) =>
    firstValueFrom(
      h.http.post(REEMBOLSOS, { importe: '10.00' }, { headers: { 'Idempotency-Key': 'K-S' } }),
    );

  it('IT-332, BR-CORE-004: la sonda de una operación autorizada sin respuesta sale SIN cuerpo, dice «no» y el reenvío conserva la autorización', async () => {
    const h = montarConSesion([{ decision: 'autorizada', autorizacionId: 'aut-9' }]);
    await reembolsoSinRespuesta(h);
    const sonda = sondarClave(h.http, API, { tipo: 'reembolso' }, 'K-S');
    const q = await reembolso(h.ctl);
    expect(q.request.body).toBeNull();
    expect(q.request.headers.get('Idempotency-Key')).toBe('K-S');
    q.flush(
      { tipo: 'regla-negocio', codigo: 'core.peticion_mal_formada' },
      { status: 400, statusText: 'x' },
    );
    expect(leerSonda(await sonda)).toBe('no');
    expect(h.memoria.cantidad).toBe(1);
    const real = reenviar(h);
    const q2 = await reembolso(h.ctl);
    expect(q2.request.body).toEqual({ importe: '10.00', autorizacionId: 'aut-9' });
    q2.flush({ ok: true });
    await real;
    expect(h.abiertas).toHaveLength(1);
  });

  for (const [titulo, estado] of [
    ['428', 428],
    ['2xx', 200],
  ] as const)
    it(`IT-332, BR-CORE-004: una sonda respondida con ${titulo} no abre diálogo ni toca la autorización recordada`, async () => {
      const h = montarConSesion([
        { decision: 'autorizada', autorizacionId: 'aut-9' },
        { decision: 'autorizada', autorizacionId: 'aut-10' },
      ]);
      await reembolsoSinRespuesta(h);
      const sonda = sondarClave(h.http, API, { tipo: 'reembolso' }, 'K-S');
      (await reembolso(h.ctl)).flush(estado === 428 ? SOLICITUD : {}, {
        status: estado,
        statusText: 'x',
      });
      expect(leerSonda(await sonda)).toBe('desconocido');
      expect(h.abiertas).toHaveLength(1);
      const real = reenviar(h);
      const q = await reembolso(h.ctl);
      expect(q.request.body).toEqual({ importe: '10.00', autorizacionId: 'aut-9' });
      q.flush({ ok: true });
      await real;
    });

  it('IT-332, BR-CORE-004: tras el «no» de la sonda, otra operación (clave nueva) no hereda la autorización', async () => {
    const h = montarConSesion([{ decision: 'autorizada', autorizacionId: 'aut-9' }]);
    await reembolsoSinRespuesta(h);
    const sonda = sondarClave(h.http, API, { tipo: 'reembolso' }, 'K-S');
    (await reembolso(h.ctl)).flush(
      { tipo: 'regla-negocio', codigo: 'core.peticion_mal_formada' },
      { status: 400, statusText: 'x' },
    );
    await sonda;
    const otra = firstValueFrom(
      h.http.post(REEMBOLSOS, { importe: '10.00' }, { headers: { 'Idempotency-Key': 'K-NUEVA' } }),
    );
    const q = await reembolso(h.ctl);
    expect(q.request.body).toEqual({ importe: '10.00' });
    q.flush({ ok: true });
    await otra;
  });

  it('IT-332, BR-CORE-004: una operación que de por sí no lleva cuerpo sí repite su autorización al reintentar', async () => {
    const h = montarConSesion([{ decision: 'autorizada', autorizacionId: 'aut-9' }]);
    const enviar = () =>
      firstValueFrom(h.http.post(RUTA, null, { headers: { 'Idempotency-Key': 'K-V' } }));
    const r = enviar().catch((e) => e);
    (await siguiente(h.ctl)).flush(SOLICITUD, R428);
    (await siguiente(h.ctl)).error(new ProgressEvent('error'), CORTE);
    await r;
    const reintento = enviar();
    const q = await siguiente(h.ctl);
    expect(q.request.body).toEqual({ autorizacionId: 'aut-9' });
    q.flush({ ok: true });
    await reintento;
    expect(h.memoria.cantidad).toBe(0);
  });
});
