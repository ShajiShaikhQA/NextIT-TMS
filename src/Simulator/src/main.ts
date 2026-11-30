/// <reference types="@angular/localize" />

import { enableProdMode, importProvidersFrom, inject, provideAppInitializer } from '@angular/core';

import { environment } from './environments/environment';
import { BrowserModule, bootstrapApplication } from '@angular/platform-browser';
import { provideAnimations } from '@angular/platform-browser/animations';
import { AppRoutingModule } from './app/app-routing.module';
import { AppComponent } from './app/app.component';
import { FleetService } from './app/core/services/fleet.service';
import { PushService } from './app/core/services/push.service';
import { AccessService } from './app/core/services/access.service';

if (environment.production) {
  enableProdMode();
}

bootstrapApplication(AppComponent, {
  providers: [
    importProvidersFrom(BrowserModule, AppRoutingModule),
    provideAnimations(),
    // Start the engines as soon as the app loads: fleet (reboots) and ADMS push (handshake, uploads, heartbeats).
    provideAppInitializer(() => {
      inject(FleetService).start();
      inject(PushService).start();
      inject(AccessService).start();
    })
  ]
}).catch((err) => console.error(err));
