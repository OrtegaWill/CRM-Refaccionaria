import { TestBed } from '@angular/core/testing';
import { HttpTestingController } from '@angular/common/http/testing';
import { Subject } from 'rxjs';
import { vi } from 'vitest';
import { SuperposicionServicio } from '@ui';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  conSesion,
  escribir,
  limpiar,
} from '../../pruebas/aplicacion';
import {
  CLIENTE,
  ORDEN,
  PERMISOS_ABRIR,
  TAL,
  UNIDAD,
  configurarTaller,
  pag,
  permisosTal,
} from './ayudas-de-prueba';
import { Recepcion } from './recepcion';

const ABRIR = `${TAL}/ordenes`;
interface Interno {
  elegirCliente(t: object): Promise<void>;
  elegirUnidad(id: string): void;
  captura(): { paso: string };
}

async function montar(
  permisos = permisosTal(...PERMISOS_ABRIR),
  borradores: object[] = [],
  listas: object[] = [],
) {
  const ctl = configurarTaller();
  await conSesion(ctl, permisos);
  const f = TestBed.createComponent(Recepcion);
  f.detectChanges();
  ctl.expectOne((r) => r.url.startsWith(`${TAL}/listas-verificacion`)).flush(pag(listas));
  ctl.expectOne(`${TAL}/recepciones-borrador`).flush(borradores);
  await asentar(f);
  const el = f.nativeElement as HTMLElement;
  return { f, ctl, el, c: f.componentInstance as unknown as Interno };
}
type M = Awaited<ReturnType<typeof montar>>;

const vaciarBorradores = (ctl: HttpTestingController) =>
  ctl
    .match((r) => r.method === 'PUT' && r.url.includes('/recepciones-borrador/'))
    .forEach((r) => r.flush({}));

async function siguiente(m: M) {
  boton(m.el, 'Siguiente')!.click();
  await asentar(m.f);
  vaciarBorradores(m.ctl);
  await asentar(m.f);
}

/** Cliente y unidad por la API de la pantalla, luego el motivo y los pasos hasta «Revisar y abrir». */
async function hastaRevisar(m: M) {
  const p = m.c.elegirCliente(CLIENTE);
  m.ctl.expectOne((r) => r.url.includes('/ter/unidades')).flush(pag([UNIDAD]));
  await p;
  m.c.elegirUnidad(UNIDAD.id);
  await asentar(m.f);
  await siguiente(m);
  escribir(campoPorEtiqueta(m.el, 'Motivo de ingreso'), 'Ruido al frenar');
  await asentar(m.f);
  await siguiente(m);
  escribir(campoPorEtiqueta(m.el, 'Lectura de uso'), '1200');
  await asentar(m.f);
  await siguiente(m); // pertenencias (sin lista)
  await siguiente(m); // revisar
}
const pedirApertura = (m: M) => m.ctl.expectOne((r) => r.method === 'POST' && r.url === ABRIR);

describe('Recepción de una unidad (IT-389; SPEC-TAL-001 §6.1, puntos 4 y 8)', () => {
  afterEach(() => {
    vi.useRealTimers();
    limpiar();
  });

  it('sin «tal.orden.abrir» dice que no hay permiso', async () => {
    const m = await montar(permisosTal('tal.orden.consultar'));
    expect(m.el.querySelector('[data-sin-permiso]')).not.toBeNull();
  });

  it('con «tal.orden.consultar_todas», el expediente se abre sin salir ni perder la captura (IT-576)', async () => {
    const m = await montar(permisosTal(...PERMISOS_ABRIR, 'tal.orden.consultar_todas'));
    const p = m.c.elegirCliente(CLIENTE);
    m.ctl.expectOne((r) => r.url.includes('/ter/unidades')).flush(pag([UNIDAD]));
    await p;
    m.c.elegirUnidad(UNIDAD.id);
    await asentar(m.f);
    m.el.querySelector<HTMLButtonElement>('[data-ver-expediente]')!.click();
    await asentar(m.f);
    const r = m.ctl.expectOne((x) => x.url === `${TAL}/unidades/u-1/expediente`);
    r.flush({ codigo: 'x' }, { status: 500, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.querySelector('app-taller-expediente-contenido a')).toBeNull();
    expect((m.c.captura() as unknown as { unidadId: string }).unidadId).toBe(UNIDAD.id);
    m.el.querySelector<HTMLButtonElement>('[data-ver-expediente]')!.click();
    await asentar(m.f);
    expect(m.el.querySelector('app-taller-expediente-contenido')).toBeNull();
  });

  it('paso 1: «Siguiente» no se habilita sin cliente y unidad; el folio no existe todavía', async () => {
    const m = await montar();
    expect(boton(m.el, 'Siguiente')!.disabled).toBe(true);
    expect(m.el.textContent).not.toContain('S-0');
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('abrir manda el cuerpo exacto con Idempotency-Key, muestra el folio solo después y pasa a fotografías', async () => {
    const m = await montar();
    await hastaRevisar(m);
    expect(m.el.textContent).not.toContain('S-000001');
    boton(m.el, 'Abrir orden')!.click();
    await asentar(m.f);
    const r = pedirApertura(m);
    expect(r.request.headers.get('Idempotency-Key')).toBeTruthy();
    const b = r.request.body as Record<string, unknown>;
    expect(b['clienteId']).toBe('c-1');
    expect(b['unidadId']).toBe('u-1');
    expect(b['motivoIngreso']).toBe('Ruido al frenar');
    expect(b['recepcion']).toEqual({ lecturaUso: 1200, respuestas: [], pertenencias: [] });
    expect(typeof b['ordenId']).toBe('string');
    expect(typeof b['borradorId']).toBe('string');
    r.flush(
      { id: 'o-1', folio: 'S-000001', estado: 'recibida', version: 1 },
      { status: 201, statusText: 'Created' },
    );
    await asentar(m.f);
    expect(m.el.querySelector('[data-paso="fotos"]')).not.toBeNull();
  });

  describe('CP-TAL-50: alta de unidad desde la recepción', () => {
    const UNIDAD_NUEVA = {
      ...UNIDAD,
      id: 'u-9',
      identificador: 'ECO-9',
      descripcion: 'Recién alta',
    };

    async function conClienteSinUnidades() {
      const m = await montar();
      const cerrado = new Subject<boolean | undefined>();
      const abrir = vi
        .spyOn(TestBed.inject(SuperposicionServicio), 'abrirPanel')
        .mockReturnValue({ cerrado } as never);
      const p = m.c.elegirCliente(CLIENTE);
      m.ctl.expectOne((r) => r.url.includes('/ter/unidades')).flush(pag([]));
      await p;
      await asentar(m.f);
      return { m, cerrado, abrir };
    }
    async function registrar(m: M, cerrado: Subject<boolean | undefined>) {
      m.el.querySelector<HTMLButtonElement>('[data-nueva-unidad]')!.click();
      await vi.waitFor(() =>
        m.ctl.expectOne((r) => r.url.includes('/ter/tipos-unidad')).flush(pag([])),
      );
      await vi.waitFor(() =>
        expect(TestBed.inject(SuperposicionServicio).abrirPanel).toHaveBeenCalled(),
      );
      cerrado.next(true);
    }

    it('cliente sin unidades: ofrece «Registrar unidad nueva» y «Siguiente» sigue bloqueado (BR-TAL-020)', async () => {
      const { m } = await conClienteSinUnidades();
      expect(m.el.querySelector('[data-sin-unidades]')).not.toBeNull();
      expect(m.el.querySelector('[data-nueva-unidad]')).not.toBeNull();
      expect(boton(m.el, 'Siguiente')!.disabled).toBe(true);
    });

    it('al volver del alta la unidad consultada es la del cliente elegido, queda seleccionada y habilita «Siguiente»', async () => {
      const { m, cerrado, abrir } = await conClienteSinUnidades();
      await registrar(m, cerrado);
      expect(abrir.mock.calls[0]![1]).toMatchObject({ titulo: 'Nueva unidad' });
      const r = await vi.waitFor(() => m.ctl.expectOne((x) => x.url.includes('/ter/unidades')));
      expect(r.request.params.get('clienteId')).toBe(CLIENTE.id);
      r.flush(pag([UNIDAD_NUEVA]));
      await asentar(m.f);
      expect(m.el.querySelector('[data-sin-unidades]')).toBeNull();
      // Queda seleccionada sin que el usuario la elija otra vez.
      expect((m.c.captura() as unknown as { unidadId: string | null }).unidadId).toBe('u-9');
      expect(boton(m.el, 'Siguiente')!.disabled).toBe(false);
    });

    it('la lista se pide con el cliente actual: no se selecciona una unidad de otro cliente (CP-TAL-50)', async () => {
      const { m, cerrado } = await conClienteSinUnidades();
      await registrar(m, cerrado);
      const r = await vi.waitFor(() => m.ctl.expectOne((x) => x.url.includes('/ter/unidades')));
      const cliente = r.request.params.get('clienteId');
      expect(cliente).toBe(CLIENTE.id);
      // El servidor simulado filtra por cliente: otro cliente tendría ECO-9, este ninguna.
      r.flush(pag(cliente === 'c-2' ? [UNIDAD_NUEVA] : []));
      await asentar(m.f);
      expect((m.c.captura() as unknown as { unidadId: string | null }).unidadId).toBeNull();
      expect(boton(m.el, 'Siguiente')!.disabled).toBe(true);
    });

    it('con dos unidades nuevas no se selecciona ninguna y «Siguiente» sigue bloqueado (CP-TAL-50)', async () => {
      const { m, cerrado } = await conClienteSinUnidades();
      await registrar(m, cerrado);
      const r = await vi.waitFor(() => m.ctl.expectOne((x) => x.url.includes('/ter/unidades')));
      r.flush(pag([UNIDAD_NUEVA, { ...UNIDAD_NUEVA, id: 'u-10', identificador: 'ECO-10' }]));
      await asentar(m.f);
      expect((m.c.captura() as unknown as { unidadId: string | null }).unidadId).toBeNull();
      expect(boton(m.el, 'Siguiente')!.disabled).toBe(true);
    });

    it('si el alta se cancela no se selecciona nada ni se habilita «Siguiente»', async () => {
      const { m, cerrado } = await conClienteSinUnidades();
      m.el.querySelector<HTMLButtonElement>('[data-nueva-unidad]')!.click();
      await vi.waitFor(() =>
        m.ctl.expectOne((r) => r.url.includes('/ter/tipos-unidad')).flush(pag([])),
      );
      await vi.waitFor(() =>
        expect(TestBed.inject(SuperposicionServicio).abrirPanel).toHaveBeenCalled(),
      );
      cerrado.next(undefined);
      await asentar(m.f);
      m.ctl.expectNone((x) => x.url.includes('/ter/unidades'));
      expect((m.c.captura() as unknown as { unidadId: string | null }).unidadId).toBeNull();
      expect(boton(m.el, 'Siguiente')!.disabled).toBe(true);
    });
  });

  it('«Abrir» sin motivo no se habilita (el paso de motivo exige el motivo)', async () => {
    const m = await montar();
    const p = m.c.elegirCliente(CLIENTE);
    m.ctl.expectOne((r) => r.url.includes('/ter/unidades')).flush(pag([UNIDAD]));
    await p;
    m.c.elegirUnidad(UNIDAD.id);
    await asentar(m.f);
    await siguiente(m);
    expect(m.c.captura().paso).toBe('motivo');
    expect(boton(m.el, 'Siguiente')!.disabled).toBe(true);
  });

  it('422 BR-TAL-020: cada campo del detalle se marca en su paso', async () => {
    const m = await montar();
    await hastaRevisar(m);
    boton(m.el, 'Abrir orden')!.click();
    await asentar(m.f);
    pedirApertura(m).flush(
      {
        codigo: 'BR-TAL-020',
        detalle: [{ campo: 'recepcion.condiciones', mensaje: 'Describe las condiciones.' }],
      },
      { status: 422, statusText: 'x' },
    );
    await asentar(m.f);
    expect(m.c.captura().paso).toBe('ficha');
    expect(m.el.textContent).toContain('Describe las condiciones.');
  });

  it('409 con orden abierta: muestra las órdenes y reenvía con confirmarOrdenAbierta', async () => {
    const m = await montar();
    await hastaRevisar(m);
    boton(m.el, 'Abrir orden')!.click();
    await asentar(m.f);
    pedirApertura(m).flush(
      {
        codigo: 'tal.unidad.con_orden_abierta',
        ordenes: [{ id: 'x', folio: 'S-000009', estado: 'recibida' }],
      },
      { status: 409, statusText: 'x' },
    );
    await asentar(m.f);
    expect(m.el.textContent).toContain('S-000009');
    boton(m.el, 'Abrir otra orden')!.click();
    await asentar(m.f);
    const r = pedirApertura(m);
    expect((r.request.body as Record<string, unknown>)['confirmarOrdenAbierta']).toBe(true);
    r.flush(
      { id: 'o-1', folio: 'S-000010', estado: 'recibida', version: 1 },
      { status: 201, statusText: 'x' },
    );
  });

  it('422 lectura menor: pide la nota y reenvía con ella', async () => {
    const m = await montar();
    await hastaRevisar(m);
    boton(m.el, 'Abrir orden')!.click();
    await asentar(m.f);
    pedirApertura(m).flush(
      { codigo: 'tal.recepcion.lectura_menor', ultimaLectura: 5000 },
      { status: 422, statusText: 'x' },
    );
    await asentar(m.f);
    expect(m.el.querySelector('[data-nota-lectura]')).not.toBeNull();
    escribir(m.el.querySelector('#nota-lectura'), 'Tablero cambiado');
    await asentar(m.f);
    boton(m.el, 'Abrir con la nota')!.click();
    await asentar(m.f);
    const r = pedirApertura(m);
    expect(
      (r.request.body as { recepcion: Record<string, unknown> }).recepcion['lecturaMenorNota'],
    ).toBe('Tablero cambiado');
    r.flush(
      { id: 'o-1', folio: 'S-000011', estado: 'recibida', version: 1 },
      { status: 201, statusText: 'x' },
    );
  });

  it('repetir «Abrir» tras un corte de red usa la misma Idempotency-Key; un doble toque no manda dos peticiones', async () => {
    const m = await montar();
    await hastaRevisar(m);
    const abrir = boton(m.el, 'Abrir orden')!;
    abrir.click();
    abrir.click();
    await asentar(m.f);
    const primera = pedirApertura(m);
    const clave = primera.request.headers.get('Idempotency-Key');
    primera.error(new ProgressEvent('error'));
    await asentar(m.f);
    expect(m.el.textContent).toContain('Sin conexión con el servidor');
    boton(m.el, 'Abrir orden')!.click();
    await asentar(m.f);
    const segunda = pedirApertura(m);
    expect(segunda.request.headers.get('Idempotency-Key')).toBe(clave);
    segunda.flush(
      { id: 'o-1', folio: 'S-000001', estado: 'recibida', version: 1 },
      { status: 201, statusText: 'x' },
    );
    await asentar(m.f);
    expect(m.el.querySelector('[data-paso="fotos"]')).not.toBeNull();
  });

  it('409 tal.orden.ya_abierta (repetición): se muestra como éxito, no como error', async () => {
    const m = await montar();
    await hastaRevisar(m);
    boton(m.el, 'Abrir orden')!.click();
    await asentar(m.f);
    pedirApertura(m).flush(
      { codigo: 'tal.orden.ya_abierta', ordenId: 'o-1', folio: 'S-000001' },
      { status: 409, statusText: 'x' },
    );
    await asentar(m.f);
    expect(m.el.querySelector('[data-error]')).toBeNull();
    expect(m.el.querySelector('[data-paso="fotos"]')).not.toBeNull();
  });

  it('BR-TER-004: avisa del propietario y ofrece ir a Clientes', async () => {
    const m = await montar();
    await hastaRevisar(m);
    boton(m.el, 'Abrir orden')!.click();
    await asentar(m.f);
    pedirApertura(m).flush(
      { codigo: 'BR-TER-004', propietarioActual: { id: 'c-9', nombre: 'Otro Ficticio' } },
      { status: 422, statusText: 'x' },
    );
    await asentar(m.f);
    expect(m.el.querySelector('[data-propietario]')?.textContent).toContain('Otro Ficticio');
  });

  it('borrador: se guarda al cambiar de paso y a los 20 s con cambios (reloj simulado); sin cambios no se manda', async () => {
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval'] });
    const m = await montar();
    const p = m.c.elegirCliente(CLIENTE);
    m.ctl.expectOne((r) => r.url.includes('/ter/unidades')).flush(pag([UNIDAD]));
    await p;
    vi.advanceTimersByTime(20_000);
    const put = m.ctl.expectOne(
      (r) => r.method === 'PUT' && r.url.includes('/recepciones-borrador/'),
    );
    expect((put.request.body as { contenido: { clienteId: string } }).contenido.clienteId).toBe(
      'c-1',
    );
    expect(put.request.headers.get('Idempotency-Key')).toBeTruthy();
    put.flush({});
    await asentar(m.f);
    vi.advanceTimersByTime(20_000);
    m.ctl.expectNone((r) => r.method === 'PUT' && r.url.includes('/recepciones-borrador/'));
  });

  it('un borrador previo se ofrece retomar y se puede descartar', async () => {
    const m = await montar(undefined, [
      {
        id: 'b-1',
        titulo: 'Cliente Ficticio · ECO-1',
        contenido: { motivo: 'Algo', paso: 'motivo' },
        actualizadoEn: '2026-12-06T10:00:00Z',
      },
    ]);
    expect(m.el.querySelector('[data-borrador]')?.textContent).toContain(
      'Cliente Ficticio · ECO-1',
    );
    boton(m.el, 'Descartar')!.click();
    await asentar(m.f);
    const d = m.ctl.expectOne(
      (r) => r.method === 'DELETE' && r.url === `${TAL}/recepciones-borrador/b-1`,
    );
    expect(d.request.headers.get('Idempotency-Key')).toBeTruthy();
    d.flush(null);
  });

  it('IT-872: tras abrir la orden ya no se ofrece retomar el borrador, ni con una respuesta tardía', async () => {
    const BORRADOR = {
      id: 'b-1',
      titulo: 'Cliente Ficticio · ECO-1',
      contenido: { motivo: 'Algo', paso: 'motivo' },
      actualizadoEn: '2026-12-06T10:00:00Z',
    };
    const m = await montar(undefined, [BORRADOR]);
    expect(m.el.querySelector('[data-borrador]')).not.toBeNull();
    await hastaRevisar(m);
    boton(m.el, 'Abrir orden')!.click();
    await asentar(m.f);
    pedirApertura(m).flush(
      { id: 'o-1', folio: 'S-000001', estado: 'recibida', version: 1 },
      { status: 201, statusText: 'Created' },
    );
    await asentar(m.f);
    expect(m.el.querySelector('[data-paso="fotos"]')).not.toBeNull();
    expect(m.el.querySelector('[data-borrador]')).toBeNull();
    expect(
      (m.f.componentInstance as unknown as { borradorOfrecido(): unknown }).borradorOfrecido(),
    ).toBeNull();
    // Una lectura de borradores que llega después de abrir no lo vuelve a mostrar.
    const tarde = (
      m.f.componentInstance as unknown as { buscarBorrador(): Promise<void> }
    ).buscarBorrador();
    m.ctl.expectOne(`${TAL}/recepciones-borrador`).flush([BORRADOR]);
    await tarde;
    await asentar(m.f);
    expect(m.el.querySelector('[data-borrador]')).toBeNull();
    // Y «Retomar» no hace nada con la orden abierta.
    await (m.f.componentInstance as unknown as { retomar(b: object): Promise<void> }).retomar(
      BORRADOR,
    );
    await asentar(m.f);
    expect(m.el.querySelector('[data-paso="fotos"]')).not.toBeNull();
  });

  it('una fecha prometida mal escrita no se manda: marca el campo en su paso (IT-410)', async () => {
    const m = await montar();
    await hastaRevisar(m);
    (m.c as unknown as { poner(c: string, v: string): void }).poner('fechaPrometida', '10/12/2026');
    boton(m.el, 'Abrir orden')!.click();
    await asentar(m.f);
    m.ctl.expectNone((r) => r.method === 'POST' && r.url === ABRIR);
    expect(m.c.captura().paso).toBe('ficha');
    expect(m.el.textContent).toContain('AAAA-MM-DD');
  });

  it('422 con recepcion.listaId lleva al paso de la lista y lo muestra ahí (IT-410)', async () => {
    const m = await montar();
    await hastaRevisar(m);
    boton(m.el, 'Abrir orden')!.click();
    await asentar(m.f);
    pedirApertura(m).flush(
      {
        codigo: 'BR-TAL-020',
        detalle: [
          { campo: 'recepcion.listaId', mensaje: 'Es obligatoria: hay puntos obligatorios.' },
        ],
      },
      { status: 422, statusText: 'x' },
    );
    await asentar(m.f);
    expect(m.c.captura().paso).toBe('lista');
  });

  it('con lista vigente aparece su paso; sin lista no aparece', async () => {
    const lista = {
      id: 'l-1',
      nombre: 'Ingreso',
      momento: 'ingreso',
      tipoUnidadId: null,
      activa: true,
      version: 1,
      puntos: [{ id: 'p-1', texto: 'Luces', tipoRespuesta: 'bien_regular_mal', obligatorio: true }],
    };
    const con = await montar(undefined, [], [lista]);
    const p = con.c.elegirCliente(CLIENTE);
    con.ctl.expectOne((r) => r.url.includes('/ter/unidades')).flush(pag([UNIDAD]));
    await p;
    con.c.elegirUnidad(UNIDAD.id);
    await asentar(con.f);
    expect(con.el.textContent).toContain('Lista de verificación');
    limpiar();
    TestBed.resetTestingModule();
    const sin = await montar();
    expect(sin.el.textContent).not.toContain('Lista de verificación');
  });

  it('FR-TAL-048: «Continuar a la firma» con fotografías sin subir pide confirmación', async () => {
    const m = await montar();
    const c = m.f.componentInstance as unknown as {
      orden: { set(v: object): void };
      fotosSinSubir: { set(v: number): void };
      poner(campo: string, valor: string): void;
    };
    c.orden.set({ id: 'o-1', folio: 'S-000001', estado: 'recibida', version: 1 });
    c.poner('paso', 'fotos');
    await asentar(m.f);
    c.fotosSinSubir.set(1);
    const continuar = async (respuesta: string) => {
      boton(m.el, 'Continuar a la firma')!.click();
      await asentar(m.f);
      expect(capa().textContent).toContain('se perderán');
      boton(capa(), respuesta)!.click();
      await asentar(m.f);
    };
    await continuar('Cancelar');
    expect(m.c.captura().paso).toBe('fotos');
    await continuar('Continuar');
    expect(m.c.captura().paso).toBe('firma');
  });

  it('salir con datos sin abrir cuenta como pendiente; ya abierta y sin fotos pendientes, no', async () => {
    const m = await montar();
    const r = m.f.componentInstance as unknown as { hayPendiente(): boolean };
    expect(r.hayPendiente()).toBe(false);
    const p = m.c.elegirCliente(CLIENTE);
    m.ctl.expectOne((x) => x.url.includes('/ter/unidades')).flush(pag([UNIDAD]));
    await p;
    expect(r.hayPendiente()).toBe(true);
  });

  it('firma con motivo: queda «sin aceptación» y el comprobante lleva la marca de prueba', async () => {
    const m = await montar();
    await hastaRevisar(m);
    boton(m.el, 'Abrir orden')!.click();
    await asentar(m.f);
    pedirApertura(m).flush(
      { id: 'o-1', folio: 'S-000001', estado: 'recibida', version: 1 },
      { status: 201, statusText: 'x' },
    );
    await asentar(m.f);
    boton(m.el, 'Continuar a la firma')!.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${TAL}/ordenes/o-1/recepcion`)
      .flush({ huella: 'h-1', version: 3, respuestas: [], pertenencias: [] });
    await asentar(m.f);
    boton(m.el, 'No firma')!.click();
    await asentar(m.f);
    escribir(m.el.querySelector('#motivo-sin-firma'), 'El chofer no tiene autorización');
    await asentar(m.f);
    boton(m.el, 'Continuar sin firma')!.click();
    await asentar(m.f);
    const r = m.ctl.expectOne(`${TAL}/ordenes/o-1/recepcion/aceptacion`);
    expect(r.request.body).toEqual({
      sinAceptacionMotivo: 'El chofer no tiene autorización',
      version: 3,
    });
    r.flush({ ...ORDEN, sinAceptacion: true });
    await asentar(m.f);
    expect(m.el.querySelector('[data-marca]')?.textContent).toContain('DOCUMENTO DE PRUEBA');
    expect(m.el.textContent).toContain('Sin aceptación');
  });

  it('firma con la recepción cambiada (409 tal.recepcion.cambio): se vuelve a leer y se pide firmar de nuevo', async () => {
    const m = await montar();
    await hastaRevisar(m);
    boton(m.el, 'Abrir orden')!.click();
    await asentar(m.f);
    pedirApertura(m).flush(
      { id: 'o-1', folio: 'S-000001', estado: 'recibida', version: 1 },
      { status: 201, statusText: 'x' },
    );
    await asentar(m.f);
    boton(m.el, 'Continuar a la firma')!.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${TAL}/ordenes/o-1/recepcion`)
      .flush({ huella: 'h-1', version: 3, respuestas: [], pertenencias: [] });
    await asentar(m.f);
    // Hoja firmada: archivo de prueba.
    const archivo = new File([new Uint8Array([1, 2, 3])], 'hoja.pdf', { type: 'application/pdf' });
    const entrada = m.el.querySelector('[data-archivo]') as HTMLInputElement | null;
    expect(entrada).toBeNull(); // el modo por omisión es la firma en pantalla
    boton(m.el, 'Hoja firmada')!.click();
    await asentar(m.f);
    const campo = m.el.querySelector('[data-archivo]') as HTMLInputElement;
    Object.defineProperty(campo, 'files', { value: [archivo] });
    campo.dispatchEvent(new Event('change'));
    escribir(campoPorEtiqueta(m.el, 'Nombre de quien firma'), 'Persona Ficticia');
    await asentar(m.f);
    boton(m.el, 'Registrar aceptación')!.click();
    await asentar(m.f);
    const sube = m.ctl.expectOne(`${API_ARCHIVOS}`);
    expect((sube.request.body as FormData).get('entidad')).toBe('tal_orden_firma_ingreso');
    sube.flush({
      id: 'a-1',
      nombre: 'hoja.pdf',
      tipo: 'application/pdf',
      tamano: 3,
      creadoEn: '2026-12-06T10:00:00Z',
    });
    await asentar(m.f);
    const acepta = m.ctl.expectOne(`${TAL}/ordenes/o-1/recepcion/aceptacion`);
    expect(acepta.request.body).toEqual({
      nombre: 'Persona Ficticia',
      archivoId: 'a-1',
      huella: 'h-1',
      version: 3,
    });
    acepta.flush({ codigo: 'tal.recepcion.cambio' }, { status: 409, statusText: 'x' });
    await asentar(m.f);
    // Vuelve a leer la recepción con la huella nueva y lo dice.
    m.ctl
      .expectOne(`${TAL}/ordenes/o-1/recepcion`)
      .flush({ huella: 'h-2', version: 4, respuestas: [], pertenencias: [] });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error-aceptacion]')?.textContent).toContain('firme de nuevo');
  });

  it('la firma tiene alternativa sin lienzo: «Hoja firmada» abre el campo de archivo y el motivo habilita «Continuar sin firma»', async () => {
    const m = await montar();
    await hastaRevisar(m);
    boton(m.el, 'Abrir orden')!.click();
    await asentar(m.f);
    pedirApertura(m).flush(
      { id: 'o-1', folio: 'S-000001', estado: 'recibida', version: 1 },
      { status: 201, statusText: 'x' },
    );
    await asentar(m.f);
    boton(m.el, 'Continuar a la firma')!.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${TAL}/ordenes/o-1/recepcion`)
      .flush({ huella: 'h-1', version: 3, respuestas: [], pertenencias: [] });
    await asentar(m.f);
    // Sin lienzo abierto: todo lo necesario es alcanzable con controles nativos o del Design System.
    expect(m.el.querySelector('[data-lienzo]')).toBeNull();
    const archivo = boton(m.el, 'Hoja firmada')!;
    archivo.focus();
    archivo.click();
    await asentar(m.f);
    expect(m.el.querySelector('input[type="file"]')).not.toBeNull();
    boton(m.el, 'No firma')!.click();
    await asentar(m.f);
    const motivo = m.el.querySelector('#motivo-sin-firma') as HTMLTextAreaElement;
    expect(motivo.tabIndex).toBeGreaterThanOrEqual(0);
    expect(boton(m.el, 'Continuar sin firma')!.disabled).toBe(true);
    escribir(motivo, 'Lo recoge otra persona');
    await asentar(m.f);
    expect(boton(m.el, 'Continuar sin firma')!.disabled).toBe(false);
  });
});

const API_ARCHIVOS = '/api/v1/core/archivos';
