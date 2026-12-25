#ifndef ASTEROID_ROTATION_INCLUDED
#define ASTEROID_ROTATION_INCLUDED

static const float MIN_DEGREES_PER_SECOND = 1.0;
static const float MAX_DEGREES_PER_SECOND = 4.0;

// Sine (x) and cosine (y) of this rock's current spin. Speed and direction are hashed from the rock's world
// position, so no per-rock data is needed. Reads the instance matrix: call after UNITY_SETUP_INSTANCE_ID.
float2 AsteroidRotationSineCosine()
{
    uint3 seed = asuint(GetObjectToWorldMatrix()._m03_m13_m23);
    float speed = lerp(MIN_DEGREES_PER_SECOND, MAX_DEGREES_PER_SECOND, GenerateHashedRandomFloat(uint4(seed, 0u)));
    float direction = GenerateHashedRandomFloat(uint4(seed, 1u)) < 0.5 ? -1.0 : 1.0;
    float2 sineCosine;
    sincos(radians(direction * speed * _Time.y), sineCosine.x, sineCosine.y);
    return sineCosine;
}

// Spins around the local Y axis: large rocks are placed upright. Culling bounds are padded for this axis
// (AsteroidSpinBounds.cs).
float3 RotateAsteroid(float3 value, float2 sineCosine)
{
    return float3(
        value.x * sineCosine.y + value.z * sineCosine.x,
        value.y,
        value.z * sineCosine.y - value.x * sineCosine.x);
}

#endif
