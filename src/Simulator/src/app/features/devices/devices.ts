import { Component } from '@angular/core';
import { SharedModule } from 'src/app/theme/shared/shared.module';

@Component({
  selector: 'app-devices',
  imports: [SharedModule],
  templateUrl: './devices.html'
})
export class Devices {}
