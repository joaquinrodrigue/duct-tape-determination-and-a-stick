// strange notes:
// - arduinos are weird; I think they to some extent reflect the analog pins halfway down?
//   like idk what's going on but with nothing plugged into the latter half of the pins the controller reflects values
//   they even use separate variables throughout the code here, so take that as you will
// - the two controller's inputs are currently staggered @ 100hz
//   one fires, 5 ms later the second fires, 5 ms later the first fires again
//   this isnt a hard 100 hz tho. it's just 10 ms of delay between polling, so really its <= 100hz
// - ok upon further research + experimentation the "neutral" inputs are slightly modified by the presence of the rest of the circuit
//   tl:dr if one controller has a fluctuation of its current (i.e. you decide to roll the joystick for example) the open ports 
//   temporarily experience lower current which gets read as a small joystick flick.
// - the buttons, being entirely digital, are not affected. however, pressing the buttons can cause a neutral spike/dip.
// - none of the above listed problems should be an issue, given that both controllers are properly set up.

// quick in-text wiring guide:
// 5V > Joystick 1 | Joystick 1 > GND, A0, A1
// 5V > Joystick 2 | Joystick 2 > GND, A3, A4
// 5V > 100ohm Resistor > Button 1 | Button 1 > A2, 220ohm Resistor > GND
// 5V > 100ohm Resistor > Button 2 | Button 2 > A5, 220ohm Resistor > GND
#define X_AXIS_1 A0
#define Y_AXIS_1 A1
#define JUMP_1 A2
#define X_AXIS_2 A3
#define Y_AXIS_2 A4
#define JUMP_2 A5

// data n stuff
bool valueChanged = true;
String xString = "0";
String yString = "0";
String jumpString = "0";
String unityString;

int prevX1 = 6500;
int prevY1 = 6500;
int prevJ1 = 500;
int prevX2 = 6500;
int prevY2 = 6500;
int prevJ2 = 500;

int id1 = 1738;
int id2 = 1739;

bool controller1Set = false;
bool controller2Set = false;

// config
int deadzone = 100;
int center = 512;
int minDiff = 25;

// basic setup
void setup() {
  Serial.begin(19200);
  pinMode(JUMP_1, INPUT);
  pinMode(X_AXIS_1, INPUT);
  pinMode(Y_AXIS_1, INPUT);
  pinMode(JUMP_2, INPUT);
  pinMode(X_AXIS_2, INPUT);
  pinMode(Y_AXIS_2, INPUT);

  // pairing
  Serial.println(id1);
  Serial.println(id2);
}

// loopy
void loop() {
  // check for pairing
  if (Serial.available() > 0) {
    int in = Serial.parseInt();
    if (in == id1) controller1Set = true;
    if (in == id2) controller2Set = true;
  }

  // controller 1
  if (controller1Set) {
    // x axis
    int xVal1 = analogRead(X_AXIS_1);
    if (xVal1 >= center - deadzone && xVal1 <= center + deadzone) xVal1 = center;
    if (xVal1 - prevX1 > minDiff || xVal1 - prevX1 < -minDiff) valueChanged = true;

    // y axis
    int yVal1 = analogRead(Y_AXIS_1);
    if (yVal1 >= center - deadzone && yVal1 <= center + deadzone) yVal1 = center;
    if (yVal1 - prevY1 > minDiff || yVal1 - prevY1 < -minDiff) valueChanged = true;

    // jump
    int jump1 = analogRead(JUMP_1);
    //Serial.println(jump);
    if (jump1 < 500) jump1 = 0;
    else jump1 = 1000;
    if (jump1 != prevJ1) valueChanged = true;

    // sending controller 1
    if (valueChanged) {
      xString = String(xVal1);
      yString = String(yVal1);
      jumpString = String(jump1);
      String idString = String(id1);
      unityString = xString + ";" + yString + ";" + jumpString  + ";" + idString;
      Serial.println(unityString);

      prevX1 = xVal1;
      prevY1 = yVal1;
      prevJ1 = jump1;
    }
  }
  
  valueChanged = false;
  delay(5);

  // controller but but 2
  if (controller2Set) {
    int xVal2 = analogRead(X_AXIS_2);
    if (xVal2 >= center - deadzone && xVal2 <= center + deadzone) xVal2 = center;
    if (xVal2 - prevX2 > minDiff || xVal2 - prevX2 < -minDiff) valueChanged = true;
    
    int yVal2 = analogRead(Y_AXIS_2);
    if (yVal2 >= center - deadzone && yVal2 <= center + deadzone) yVal2 = center;
    if (yVal2 - prevY2 > minDiff || yVal2 - prevY2 < -minDiff) valueChanged = true;

    int jump2 = analogRead(JUMP_2);
    if (jump2 < 500) jump2 = 0;
    else jump2 = 1000;
    if (jump2 != prevJ2) valueChanged = true;

    // sending controller 2
    if (valueChanged) {
      xString = String(xVal2);
      yString = String(yVal2);
      jumpString = String(jump2);
      String idString = String(id2);
      unityString = xString + ";" + yString + ";" + jumpString  + ";" + idString;
      Serial.println(unityString);

      prevX2 = xVal2;
      prevY2 = yVal2;
      prevJ2 = jump2;
    }
  }

  valueChanged = false;
  delay(5);
  // tl:dr 
  // read component
  // if component less than threshold
  //    if value for component not equal to -1 (or whatever)
  //        set value for component to -1
  //        value change = true
  // 
  // if value changed
  //    construct unity string
  //    print unity string to serial
  //    value change = false
  //    delay 20ms
  //    (delay time should probably be about a frame, but that's also likely to cause some jitteryness; too long and its laggy as fuck)
  // 
  // due to our unique, arcade-cabinet style design, we have two copies of the controller code in one
  // so the arduino sends two controllers of input at once
  // power demands? joysticks want +5v and splitting the 5v input between two might underpower them
}
