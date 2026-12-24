import { FilasServicio } from '@ui/pesados';
import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  componenteDe,
  conSesion,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { CRM, REGISTRAR, configurarCrm, pag, permisosCrm } from './ayudas-de-prueba';
import { Prospectos } from './prospectos';
import { HIJAS_CRM, SUBSECCIONES_CRM } from './rutas';

// IT-432 (PC1; SPEC-CRM-002 §5 a §7; US-CRM-010). Literales de rutas, cuerpos y códigos copiados del servidor
// (`RutasDeCrm.cs`, `ErroresCrm.cs`), no de los tipos de la aplicación (L4). Datos ficticios.
const ADMINISTRAR = 'crm.oportunidad.administrar';
const LISTA = `${CRM}/prospectos?pagina=1&tamano=50`;

const PROSPECTO = {
  tercero: { id: 't-7', nombre: 'Prospecto Ficticio Uno' },
  origen: 'mostrador',
  interes: 'Frenos para camión',
  calificacion: 'tibio',
  roles: ['prospecto'],
  convertidoEn: null,
  convertidoPor: null,
  registradoPor: { id: 'u-1', nombre: 'Luis Prueba' },
  registradoEn: '2026-12-01T10:00:00-06:00',
  version: 2,
};

async function montar(permisos = permisosCrm(ADMINISTRAR), datos: object[] = [PROSPECTO]) {
  const ctl = configurarCrm();
  await conSesion(ctl, permisos);
  const f = TestBed.createComponent(Prospectos);
  f.detectChanges();
  await asentar(f);
  ctl.expectOne(LISTA).flush(pag(datos));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

async function abrirFicha(m: Awaited<ReturnType<typeof montar>>, p: object = PROSPECTO) {
  void componenteDe<{ abrir(id: string, p: object): Promise<void> }>(m.el).abrir('t-7', p);
  await asentar(m.f);
}

const alerta = () => capa().querySelector<HTMLElement>('[role="alertdialog"]');

describe('Prospectos (IT-432; SPEC-CRM-002 §6.1; US-CRM-010)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('lista con origen, calificación y estado en texto, no solo color', async () => {
    const m = await montar();
    const t = m.el.textContent ?? '';
    expect(t).toContain('Prospecto Ficticio Uno');
    expect(t).toContain('mostrador');
    expect(t).toContain('tibio');
    expect(t).toContain('Prospecto');
    expect(t).toContain('01/12/2026');
  });

  it('vacío: «Aún no hay prospectos.»', async () => {
    const m = await montar(permisosCrm(ADMINISTRAR), []);
    expect(m.el.textContent).toContain('Aún no hay prospectos.');
  });

  it('error del servidor: aviso y reintento', async () => {
    const ctl = configurarCrm();
    await conSesion(ctl, permisosCrm(ADMINISTRAR));
    const f = TestBed.createComponent(Prospectos);
    f.detectChanges();
    await asentar(f);
    ctl.expectOne(LISTA).flush({ codigo: 'core.error' }, { status: 500, statusText: 'Error' });
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    expect(el.querySelector('[data-error]')).not.toBeNull();
    expect(el.querySelector('ui-tabla')).toBeNull();
    (el.querySelector('[data-reintentar]') as HTMLElement).click();
    await asentar(f);
    ctl.expectOne(LISTA).flush(pag([PROSPECTO]));
  });

  it('el filtro «Convertidos» pide convertido=true', async () => {
    const m = await montar();
    boton(m.el, 'Convertidos')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${LISTA}&convertido=true`).flush(pag([]));
  });

  it('sin ningún permiso de CRM no hay lista ni petición', async () => {
    const ctl = configurarCrm();
    await conSesion(ctl, permisosCrm());
    const f = TestBed.createComponent(Prospectos);
    f.detectChanges();
    await asentar(f);
    ctl.expectNone(LISTA);
    expect((f.nativeElement as HTMLElement).textContent).toContain(
      'No tienes permiso para ver los prospectos',
    );
  });

  it('CP-PC1-03: solo con crm.oportunidad.administrar hay «Nuevo prospecto»', async () => {
    const solo = await montar(permisosCrm(REGISTRAR));
    expect(boton(solo.el, 'Nuevo prospecto')).toBeNull();
  });

  describe('alta (BR-TER-001)', () => {
    async function abrirAlta(m: Awaited<ReturnType<typeof montar>>) {
      boton(m.el, 'Nuevo prospecto')?.click();
      await asentar(m.f);
    }

    it('cuerpo exacto con clave; lo vacío no viaja; la lista se vuelve a pedir', async () => {
      const m = await montar();
      await abrirAlta(m);
      escribir(campoPorEtiqueta(capa(), 'Nombre'), ' Prospecto Ficticio Dos ');
      escribir(campoPorEtiqueta(capa(), 'Teléfono'), '5550000002');
      escribir(campoPorEtiqueta(capa(), 'Origen'), 'recomendación');
      boton(capa(), 'Guardar')?.click();
      await asentar(m.f);
      const r = m.ctl.expectOne(`${CRM}/prospectos`);
      expect(r.request.method).toBe('POST');
      expect(r.request.body).toEqual({
        nombre: 'Prospecto Ficticio Dos',
        telefono: '5550000002',
        origen: 'recomendación',
      });
      expect(r.request.headers.get('Idempotency-Key')).toBeTruthy();
      r.flush(PROSPECTO);
      await asentar(m.f);
      m.ctl.expectOne(LISTA).flush(pag([PROSPECTO]));
    });

    it('sin nombre o sin teléfono ni correo no sale nada y cada error queda en su campo', async () => {
      const m = await montar();
      await abrirAlta(m);
      boton(capa(), 'Guardar')?.click();
      await asentar(m.f);
      m.ctl.expectNone(`${CRM}/prospectos`);
      expect(capa().textContent).toContain('Escriba el nombre.');
      expect(capa().textContent).toContain('Escriba un teléfono o un correo.');
    });

    it('BR-TER-001: 409 posible_duplicado avisa y ofrece al existente; no se crea ni se recarga', async () => {
      const m = await montar();
      await abrirAlta(m);
      escribir(campoPorEtiqueta(capa(), 'Nombre'), 'Otro Nombre Ficticio');
      escribir(campoPorEtiqueta(capa(), 'Teléfono'), '5550000001');
      boton(capa(), 'Guardar')?.click();
      await asentar(m.f);
      m.ctl.expectOne(`${CRM}/prospectos`).flush(
        {
          codigo: 'crm.prospecto.posible_duplicado',
          mensaje: 'Ya existe un tercero con ese teléfono',
          existente: 't-9',
        },
        { status: 409, statusText: 'Conflict' },
      );
      await asentar(m.f);
      expect(capa().querySelector('[data-duplicado]')).not.toBeNull();
      m.ctl.expectNone(LISTA);
      (capa().querySelector('[data-usar-existente]') as HTMLElement).click();
      await asentar(m.f);
      m.ctl.expectOne(`${CRM}/prospectos/t-9`).flush({
        ...PROSPECTO,
        tercero: { id: 't-9', nombre: 'Existente Ficticio' },
      });
      await asentar(m.f);
      expect(capa().textContent).toContain('Existente Ficticio');
    });

    it('respuesta perdida: congelado y se repite con la misma clave', async () => {
      const m = await montar();
      await abrirAlta(m);
      escribir(campoPorEtiqueta(capa(), 'Nombre'), 'Prospecto Ficticio Dos');
      escribir(campoPorEtiqueta(capa(), 'Teléfono'), '5550000002');
      boton(capa(), 'Guardar')?.click();
      await asentar(m.f);
      const primero = m.ctl.expectOne(`${CRM}/prospectos`);
      const clave = primero.request.headers.get('Idempotency-Key');
      primero.error(new ProgressEvent('error'), { status: 0 });
      await asentar(m.f);
      expect(capa().querySelector('[data-por-confirmar]')).not.toBeNull();
      expect(campoPorEtiqueta(capa(), 'Nombre')?.disabled).toBe(true);
      boton(capa(), 'Repetir el envío')?.click();
      await asentar(m.f);
      const segundo = m.ctl.expectOne(`${CRM}/prospectos`);
      expect(segundo.request.headers.get('Idempotency-Key')).toBe(clave);
      segundo.flush(PROSPECTO);
      await asentar(m.f);
      m.ctl.expectOne(LISTA).flush(pag([PROSPECTO]));
    });
  });

  describe('ficha', () => {
    it('muestra los datos, sin axe violaciones', async () => {
      const m = await montar();
      await abrirFicha(m);
      expect(capa().querySelector('[data-origen]')?.textContent).toContain('mostrador');
      expect(capa().querySelector('[data-interes]')?.textContent).toContain('Frenos para camión');
      expect(await violacionesAxe(capa())).toEqual([]);
    });

    it('CP-PC1-03: con solo crm.actividad.registrar no hay Corregir ni Convertir', async () => {
      const m = await montar(permisosCrm(REGISTRAR));
      await abrirFicha(m);
      expect(capa().querySelector('[data-corregir]')).toBeNull();
      expect(capa().querySelector('[data-convertir]')).toBeNull();
    });

    it('CP-PC1-02: corregir manda solo lo cambiado, null si se vació, y la version', async () => {
      const m = await montar();
      await abrirFicha(m);
      (capa().querySelector('[data-corregir]') as HTMLElement).click();
      await asentar(m.f);
      // Sin cambios no sale nada.
      boton(capa(), 'Guardar')?.click();
      await asentar(m.f);
      m.ctl.expectNone(`${CRM}/prospectos/t-7`);
      (capa().querySelector('[data-corregir]') as HTMLElement).click();
      await asentar(m.f);
      escribir(campoPorEtiqueta(capa(), 'Calificación'), 'caliente');
      escribir(campoPorEtiqueta(capa(), 'Origen'), '');
      boton(capa(), 'Guardar')?.click();
      await asentar(m.f);
      const r = m.ctl.expectOne(`${CRM}/prospectos/t-7`);
      expect(r.request.method).toBe('PUT');
      expect(r.request.body).toEqual({ calificacion: 'caliente', origen: null, version: 2 });
      expect(r.request.headers.get('Idempotency-Key')).toBeTruthy();
      r.flush({ ...PROSPECTO, calificacion: 'caliente', origen: null, version: 3 });
      await asentar(m.f);
      m.ctl.expectOne(LISTA).flush(pag([PROSPECTO]));
    });

    it('409 de versión: relee, conserva lo escrito y no reenvía solo', async () => {
      const m = await montar();
      await abrirFicha(m);
      (capa().querySelector('[data-corregir]') as HTMLElement).click();
      await asentar(m.f);
      escribir(campoPorEtiqueta(capa(), 'Calificación'), 'caliente');
      boton(capa(), 'Guardar')?.click();
      await asentar(m.f);
      m.ctl
        .expectOne(`${CRM}/prospectos/t-7`)
        .flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'Conflict' });
      await asentar(m.f);
      m.ctl.expectOne(`${CRM}/prospectos/t-7`).flush({ ...PROSPECTO, origen: 'web', version: 3 });
      await asentar(m.f);
      expect(capa().querySelector('[data-cambios]')).not.toBeNull();
      expect(campoPorEtiqueta(capa(), 'Calificación')?.value).toBe('caliente');
      expect(campoPorEtiqueta(capa(), 'Origen')?.value).toBe('web');
      m.ctl.expectNone((r) => r.method === 'PUT');
    });

    it('AC-CRM-04: convertir pide confirmación y manda POST /convertir con clave', async () => {
      const m = await montar();
      await abrirFicha(m);
      (capa().querySelector('[data-convertir]') as HTMLElement).click();
      await asentar(m.f);
      // Sin confirmar no sale nada.
      m.ctl.expectNone(`${CRM}/prospectos/t-7/convertir`);
      boton(alerta() as HTMLElement, 'Convertir')?.click();
      await asentar(m.f);
      const r = m.ctl.expectOne(`${CRM}/prospectos/t-7/convertir`);
      expect(r.request.method).toBe('POST');
      expect(r.request.headers.get('Idempotency-Key')).toBeTruthy();
      r.flush({
        ...PROSPECTO,
        roles: ['prospecto', 'cliente'],
        convertidoEn: '2026-12-07T10:00:00-06:00',
      });
      await asentar(m.f);
      m.ctl.expectOne(LISTA).flush(pag([PROSPECTO]));
    });

    it('BR-CRM-001: 422 ya_es_cliente se muestra en su lugar y se relee lo vigente', async () => {
      const m = await montar();
      await abrirFicha(m);
      (capa().querySelector('[data-convertir]') as HTMLElement).click();
      await asentar(m.f);
      boton(alerta() as HTMLElement, 'Convertir')?.click();
      await asentar(m.f);
      m.ctl
        .expectOne(`${CRM}/prospectos/t-7/convertir`)
        .flush(
          { codigo: 'crm.prospecto.ya_es_cliente', mensaje: 'x' },
          { status: 422, statusText: 'Unprocessable' },
        );
      await asentar(m.f);
      m.ctl.expectOne(`${CRM}/prospectos/t-7`).flush({
        ...PROSPECTO,
        roles: ['prospecto', 'cliente'],
        convertidoEn: '2026-12-06T10:00:00-06:00',
      });
      await asentar(m.f);
      expect(capa().querySelector('[data-error]')?.textContent).toContain('ya es cliente');
      expect(capa().querySelector('[data-convertir]')).toBeNull();
    });

    it('respuesta perdida al convertir: se repite con la misma clave', async () => {
      const m = await montar();
      await abrirFicha(m);
      (capa().querySelector('[data-convertir]') as HTMLElement).click();
      await asentar(m.f);
      boton(alerta() as HTMLElement, 'Convertir')?.click();
      await asentar(m.f);
      const primero = m.ctl.expectOne(`${CRM}/prospectos/t-7/convertir`);
      const clave = primero.request.headers.get('Idempotency-Key');
      primero.error(new ProgressEvent('error'), { status: 0 });
      await asentar(m.f);
      expect(capa().querySelector('[data-por-confirmar]')).not.toBeNull();
      boton(capa(), 'Repetir el envío')?.click();
      await asentar(m.f);
      const segundo = m.ctl.expectOne(`${CRM}/prospectos/t-7/convertir`);
      expect(segundo.request.headers.get('Idempotency-Key')).toBe(clave);
      segundo.flush({ ...PROSPECTO, convertidoEn: '2026-12-07T10:00:00-06:00' });
      await asentar(m.f);
      m.ctl.expectOne(LISTA).flush(pag([PROSPECTO]));
    });
  });
});

describe('Menú de Seguimiento (IT-432)', () => {
  it('CP-PC1-03: «Prospectos» y «Oportunidades» están en el menú solo con crm.oportunidad.administrar y tienen ruta', () => {
    const ver = (...nombres: string[]) =>
      SUBSECCIONES_CRM.filter((s) =>
        s.condicion
          ? s.condicion(permisosCrm(...nombres))
          : permisosCrm(...nombres).some((p) => p.permiso === s.permiso),
      ).map((s) => s.ruta);
    // IT-439: con administrar también aparece «Embudo» (lo lee quien administra oportunidades).
    expect(ver(ADMINISTRAR)).toEqual(['prospectos', 'oportunidades', 'embudo', 'segmentos']);
    expect(ver(REGISTRAR)).not.toContain('prospectos');
    expect(HIJAS_CRM.map((r) => r.path)).toEqual(
      expect.arrayContaining(['prospectos', 'oportunidades', 'segmentos']),
    );
  });

  it('IT-514: el tamaño de página sale del interruptor «Ver 50 filas»: ajustado pide lo que cabe, encendido 50', async () => {
    const m = await montar();
    TestBed.inject(FilasServicio).ver50.set(false); // diseño 2026-12: encendido por omisión
    const el = m.f.nativeElement as HTMLElement;
    expect(el.querySelector('ui-interruptor-filas [data-ver-50]')).not.toBeNull();
    TestBed.inject(FilasServicio).ajustarA(38 + 13 * 36);
    m.f.detectChanges();
    m.ctl
      .expectOne(`${CRM}/prospectos?pagina=1&tamano=13`)
      .flush({ datos: [], pagina: 1, tamano: 50, total: 0 });
    await asentar(m.f);
    (el.querySelector('[data-ver-50]') as HTMLInputElement).click();
    m.f.detectChanges();
    m.ctl
      .expectOne(`${CRM}/prospectos?pagina=1&tamano=50`)
      .flush({ datos: [], pagina: 1, tamano: 50, total: 0 });
    await asentar(m.f);
  });
});
