let firebaseAuth;
let sdk;

export async function prepare(configuration) {
    const [appSdk, authSdk] = await Promise.all([
        import("https://www.gstatic.com/firebasejs/12.18.0/firebase-app.js"),
        import("https://www.gstatic.com/firebasejs/12.18.0/firebase-auth.js")
    ]);
    sdk = authSdk;
    const app = appSdk.getApps().length ? appSdk.getApp() : appSdk.initializeApp(configuration);
    firebaseAuth = sdk.getAuth(app);
    await sdk.setPersistence(firebaseAuth, sdk.inMemoryPersistence);
}

export async function signIn() {
    if (!firebaseAuth) throw new Error("Firebase is not configured.");
    const result = await sdk.signInWithPopup(firebaseAuth, new sdk.GoogleAuthProvider());
    try {
        return await result.user.getIdToken(true);
    } finally {
        await sdk.signOut(firebaseAuth);
    }
}
