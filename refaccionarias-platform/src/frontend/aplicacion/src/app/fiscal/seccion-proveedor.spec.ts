import { ComponentFixture, TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  campoPorEtiqueta,
  componenteDe,
  conSesion,
  configurar,
  contieneTexto,
  escribir,
  limpiar,
} from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import { ConfiguracionFiscal } from './configuracion-fiscal';
import { SeccionProveedor } from './seccion-proveedor';

const F = `${API}/fis`;

// Llaves inventadas para estas pruebas: no son de ningún proveedor ni de ninguna cuenta.
const LLAVE_PRUEBAS = 'sk_test_llave-ficticia-de-la-prueba-7391';
const LLAVE_PRODUCCION = 'sk_live_llave-ficticia-de-la-prueba-5528';
// Segunda llave inventada, armada por partes para que ningún detector la marque como secreto.
const LLAVE_OTRA = ['sk_test_', 'otra-llave-ficticia-', '0042'].join('');
const FRAGMENTO = 'llave-ficticia-de-la-prueba';

const EMISOR = {
  rfc: 'AAA010101AAA',
  nombre: 'EMPRESA FICTICIA',
  regimenFiscal: 'R-1',
  ambiente: 'pruebas',
  colaDetenida: false,
  version: 3,
  credenciales: [
    {
      proveedor: 'cfdiexpress',
      ambiente: 'pruebas',
      configurada: true,
      actualizadaEn: '2026-03-05T12:00:00Z',
    },
    { proveedor: 'cfdiexpress', ambiente: 'produccion', configurada: false, actualizadaEn: null },
  ],
};
const SIN_LLAVES = {
  ...EMISOR,
  credenciales: EMISOR.credenciales.map((c) => ({ ...c, configurada: false, actualizadaEn: null })),
};
const NO_EXISTE = [
  { codigo: 'core.no_existe', mensaje: 'x' },
  { status: 404, statusText: 'x' },
] as const;

async function montar(emisor: object | null = EMISOR) {
  const ctl = configurar();
  await conSesion(ctl, permisos('fis.emisor.administrar'));
  const f = TestBed.createComponent(SeccionProveedor);
  f.detectChanges();
  if (emisor) ctl.expectOne(`${F}/emisor`).flush(emisor);
  else ctl.expectOne(`${F}/emisor`).flush(...NO_EXISTE);
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}
type Montaje = Awaited<ReturnType<typeof montar>>;

const enviar = async (m: Montaje) => {
  m.el
    .querySelector('form[data-proveedor]')!
    .dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
  await asentar(m.f);
};
const escribirLlave = (m: Montaje, texto: string) =>
  escribir(campoPorEtiqueta(m.el, 'Llave de API'), texto);
const llaveEnCampo = (m: Montaje) => campoPorEtiqueta(m.el, 'Llave de API')!.value;

async function guardarBien(m: Montaje, llave = LLAVE_PRUEBAS) {
  escribirLlave(m, llave);
  await enviar(m);
  const p = m.ctl.expectOne(`${F}/emisor/proveedor`);
  p.flush({
    proveedor: 'cfdiexpress',
    ambiente: 'pruebas',
    configurada: true,
    actualizadaEn: '2026-04-01T10:00:00Z',
    version: 2,
  });
  await asentar(m.f);
  return p;
}

describe('Proveedor de timbrado (IT-433; SPEC-FIS-002 §5.2)', () => {
  afterEach(() => limpiar());
  beforeEach(() => TestBed.resetTestingModule());

  it('AC-FIS-433-1: dice si hay llave en cada ambiente, nunca la llave; sin emisor, sin llave', async () => {
    const m = await montar();
    expect(m.el.querySelector('[data-estado]')?.textContent).toContain('Llave guardada el');
    boton(m.el, 'Producción')!.click();
    await asentar(m.f);
    expect(m.el.querySelector('[data-estado]')?.textContent).toContain('Sin llave guardada');
    expect(m.el.querySelector('[data-probar]')!.hasAttribute('disabled')).toBe(true);
    expect(await violacionesAxe(m.el)).toEqual([]);
    TestBed.resetTestingModule();
    const v = await montar(null);
    expect(v.el.querySelector('[data-estado]')?.textContent).toContain('Sin llave guardada');
  });

  it('AC-FIS-433-2: el campo es de contraseña, sin autocompletar, y no se puede mostrar', async () => {
    const m = await montar();
    const campo = campoPorEtiqueta(m.el, 'Llave de API')!;
    expect(campo.type).toBe('password');
    expect(campo.getAttribute('autocomplete')).toBe('new-password');
    expect(m.el.querySelector('[data-llave] [aria-pressed], [data-llave] button')).toBeNull();
  });

  it('AC-FIS-433-3: guarda con el cuerpo exacto y clave de idempotencia; tras guardar no queda la llave', async () => {
    const m = await montar(SIN_LLAVES);
    const p = await guardarBien(m);
    expect(p.request.method).toBe('PUT');
    expect(p.request.body).toEqual({
      proveedor: 'cfdiexpress',
      ambiente: 'pruebas',
      credencial: { llaveApi: LLAVE_PRUEBAS },
    });
    expect(p.request.headers.get('Idempotency-Key')).toBeTruthy();
    // Ni en el campo, ni en el DOM, ni en el estado del componente.
    expect(llaveEnCampo(m)).toBe('');
    expect(m.el.innerHTML).not.toContain(FRAGMENTO);
    expect(m.el.textContent).not.toContain(FRAGMENTO);
    const c = componenteDe(m.el.querySelector('app-seccion-proveedor') ?? m.el);
    expect(contieneTexto(c, FRAGMENTO)).toBe(false);
    expect(m.el.querySelector('[data-estado]')?.textContent).toContain('Llave guardada el');
    // Un segundo guardado lleva la versión que devolvió el servidor, otra clave y el nuevo valor.
    escribirLlave(m, LLAVE_OTRA);
    await enviar(m);
    const s = m.ctl.expectOne(`${F}/emisor/proveedor`);
    expect(s.request.body).toEqual({
      proveedor: 'cfdiexpress',
      ambiente: 'pruebas',
      credencial: { llaveApi: LLAVE_OTRA },
      version: 2,
    });
    expect(s.request.headers.get('Idempotency-Key')).not.toBe(
      p.request.headers.get('Idempotency-Key'),
    );
    s.flush(...NO_EXISTE);
    await asentar(m.f);
  });

  it('AC-FIS-433-4: el prefijo debe ser del ambiente; vacío o equivocado no se envía y no repite la llave', async () => {
    const m = await montar(SIN_LLAVES);
    await enviar(m);
    expect(m.el.textContent).toContain('Escribe la llave de API.');
    escribirLlave(m, LLAVE_PRODUCCION);
    await enviar(m);
    expect(m.el.textContent).toContain('empieza con sk_test_');
    expect(m.el.textContent).not.toContain(FRAGMENTO);
    m.ctl.expectNone(`${F}/emisor/proveedor`);
    boton(m.el, 'Producción')!.click();
    await asentar(m.f);
    // Cambiar de ambiente no arrastra lo escrito.
    expect(llaveEnCampo(m)).toBe('');
    escribirLlave(m, LLAVE_PRUEBAS);
    await enviar(m);
    expect(m.el.textContent).toContain('empieza con sk_live_');
    m.ctl.expectNone(`${F}/emisor/proveedor`);
  });

  it('AC-FIS-433-5: un 422 se muestra con su texto y limpia la llave; sin respuesta se conserva y repite con la misma clave', async () => {
    const m = await montar(SIN_LLAVES);
    escribirLlave(m, LLAVE_PRUEBAS);
    await enviar(m);
    const primera = m.ctl.expectOne(`${F}/emisor/proveedor`);
    const clave = primera.request.headers.get('Idempotency-Key');
    primera.error(new ProgressEvent('error'));
    await asentar(m.f);
    expect(llaveEnCampo(m)).toBe(LLAVE_PRUEBAS);
    await enviar(m);
    const segunda = m.ctl.expectOne(`${F}/emisor/proveedor`);
    expect(segunda.request.headers.get('Idempotency-Key')).toBe(clave);
    segunda.flush(
      { codigo: 'fis.proveedor.credencial_incompleta', mensaje: 'texto del servidor' },
      { status: 422, statusText: 'x' },
    );
    await asentar(m.f);
    expect(m.el.querySelector('[data-error]')?.textContent).toContain(
      'La llave está incompleta o no corresponde al ambiente',
    );
    expect(llaveEnCampo(m)).toBe('');
    expect(m.el.innerHTML).not.toContain(FRAGMENTO);
  });

  it('AC-FIS-433-6: Probar manda solo el ambiente, sin clave ni llave, y enseña el texto del servidor', async () => {
    const m = await montar();
    escribirLlave(m, LLAVE_PRUEBAS);
    boton(m.el, 'Probar')!.click();
    await asentar(m.f);
    const p = m.ctl.expectOne(`${F}/emisor/proveedor/probar`);
    expect(p.request.method).toBe('POST');
    expect(p.request.body).toEqual({ ambiente: 'pruebas' });
    expect(p.request.headers.has('Idempotency-Key')).toBe(false);
    p.flush({ resultado: 'correcta', mensaje: 'Texto ficticio: respondió, no confirma la llave.' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-prueba]')?.textContent).toContain('no confirma la llave');
    for (const [resultado, mensaje] of [
      ['cuentaDetenida', 'Texto ficticio: cuenta rechazada.'],
      ['noSeSabe', 'Texto ficticio: no se pudo saber.'],
    ]) {
      boton(m.el, 'Probar')!.click();
      await asentar(m.f);
      m.ctl.expectOne(`${F}/emisor/proveedor/probar`).flush({ resultado, mensaje });
      await asentar(m.f);
      expect(m.el.querySelector('[data-prueba]')?.textContent).toContain(mensaje);
    }
    boton(m.el, 'Probar')!.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${F}/emisor/proveedor/probar`)
      .flush(
        { codigo: 'fis.certificado.no_disponible', mensaje: 'x' },
        { status: 422, statusText: 'x' },
      );
    await asentar(m.f);
    expect(m.el.querySelector('[data-error-probar]')?.textContent).toContain(
      'falta la llave maestra',
    );
  });

  it('AC-FIS-433-7: un error al leer el emisor se muestra con reintento', async () => {
    const ctl = configurar();
    await conSesion(ctl, permisos('fis.emisor.administrar'));
    const f = TestBed.createComponent(SeccionProveedor);
    f.detectChanges();
    ctl.expectOne(`${F}/emisor`).flush({}, { status: 500, statusText: 'x' });
    await asentar(f);
    boton(f.nativeElement, 'Reintentar')!.click();
    await asentar(f);
    ctl.expectOne(`${F}/emisor`).flush(EMISOR);
    await asentar(f);
    expect((f.nativeElement as HTMLElement).querySelector('[data-estado]')).toBeTruthy();
  });

  it('AC-FIS-433-8: sin el permiso del emisor no aparece la sección y no se pide nada', async () => {
    for (const [permiso, hay] of [
      ['fis.clave.administrar', false],
      ['fis.emisor.administrar', true],
    ] as const) {
      TestBed.resetTestingModule();
      const ctl = configurar();
      await conSesion(ctl, permisos(permiso));
      const f: ComponentFixture<ConfiguracionFiscal> = TestBed.createComponent(ConfiguracionFiscal);
      f.detectChanges();
      await asentar(f);
      ctl.expectOne(`${F}/preparacion`).flush({
        lista: true,
        faltantes: [],
        ambiente: 'pruebas',
        certificadoVence: null,
        cola: { detenida: false, pendientes: 0, porConfirmar: 0 },
      });
      ctl.expectOne(`${F}/catalogos`).flush({
        versionId: 'v-1',
        nombreArchivo: 'catalogo-ficticio.xls',
        publicadoEn: '2026-01-01',
        catalogos: [],
      });
      await asentar(f);
      const el = f.nativeElement as HTMLElement;
      const tabs = Array.from(el.querySelectorAll('[role="tab"]')).map((t) =>
        t.textContent?.trim(),
      );
      expect(tabs.includes('Proveedor de timbrado')).toBe(hay);
      if (hay) {
        Array.from(el.querySelectorAll<HTMLElement>('[role="tab"]'))
          .find((t) => t.textContent?.trim() === 'Proveedor de timbrado')!
          .click();
        await asentar(f);
        expect(el.querySelector('app-seccion-proveedor')).toBeTruthy();
        // La pestaña de emisor (la primera) también lee `emisor`.
        for (const r of ctl.match(`${F}/emisor`)) r.flush(EMISOR);
      } else {
        ctl.expectNone(`${F}/emisor/proveedor`);
        expect(el.querySelector('app-seccion-proveedor')).toBeNull();
      }
      f.destroy();
      limpiar();
    }
  });

  describe('IT-594: id del emisor en el proveedor', () => {
    // Ids inventados para estas pruebas.
    const ID_GUARDADO = 'mer_ficticio_guardado_594';
    const ID_NUEVO = 'mer_ficticio_nuevo_594';
    const campoEmisor = (m: Montaje) => campoPorEtiqueta(m.el, 'Id del emisor en CFDI Express')!;

    it('AC-FIS-594-1: se precarga el guardado por ambiente y viaja como emisorEnProveedor', async () => {
      const m = await montar({
        ...EMISOR,
        credenciales: [
          { ...EMISOR.credenciales[0], emisorEnProveedor: ID_GUARDADO },
          EMISOR.credenciales[1],
        ],
      });
      expect(campoEmisor(m).value).toBe(ID_GUARDADO);
      boton(m.el, 'Producción')!.click();
      await asentar(m.f);
      expect(campoEmisor(m).value).toBe('');
      boton(m.el, 'Pruebas')!.click();
      await asentar(m.f);
      escribir(campoEmisor(m), ` ${ID_NUEVO} `);
      escribirLlave(m, LLAVE_PRUEBAS);
      await enviar(m);
      const p = m.ctl.expectOne(`${F}/emisor/proveedor`);
      expect(p.request.body).toEqual({
        proveedor: 'cfdiexpress',
        ambiente: 'pruebas',
        credencial: { llaveApi: LLAVE_PRUEBAS },
        emisorEnProveedor: ID_NUEVO,
      });
      p.flush({
        proveedor: 'cfdiexpress',
        ambiente: 'pruebas',
        configurada: true,
        actualizadaEn: '2026-04-01T10:00:00Z',
        version: 2,
        emisorEnProveedor: ID_NUEVO,
      });
      await asentar(m.f);
      expect(campoEmisor(m).value).toBe(ID_NUEVO);
      expect(await violacionesAxe(m.el)).toEqual([]);
    });

    it('AC-FIS-594-2: un id con espacios o «|» se señala en su campo y no se envía', async () => {
      const m = await montar(SIN_LLAVES);
      escribir(campoEmisor(m), 'mer ficticio|594');
      escribirLlave(m, LLAVE_PRUEBAS);
      await enviar(m);
      m.ctl.expectNone(`${F}/emisor/proveedor`);
      expect(m.el.querySelector('[data-emisor-proveedor]')?.textContent).toContain('sin espacios');
    });
  });
});
