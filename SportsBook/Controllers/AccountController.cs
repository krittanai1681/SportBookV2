using System;
using System.Data;
using System.Data.SqlClient;
using System.Security.Cryptography;
using System.Text;
using System.Web;
using System.Web.Mvc;
using SportsBook.Data;

namespace SportsBook.Controllers
{
    public class AccountController : Controller
    {
        [HttpGet]
        public ActionResult Login() => View();

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Login(string email, string password)
        {
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            {
                ViewBag.Error = "กรุณากรอกอีเมลและรหัสผ่าน";
                return View();
            }
            var hash = Sha256(password);
            string sql = "SELECT UserId, FullName, Role, Status, IsDeleted FROM Users WHERE Email=@e";
            var dt = Db.Query(sql, new SqlParameter("@e", email));
            if (dt.Rows.Count == 0) { ViewBag.Error = "ไม่พบบัญชี"; return View(); }

            var row = dt.Rows[0];
            if ((bool)row["IsDeleted"]) { ViewBag.Error = "บัญชีถูกลบ"; return View(); }
            if (row["Status"].ToString() == "บล็อก") { ViewBag.Error = "บัญชีถูกบล็อก"; return View(); }

            // verify password
            string sqlPw = "SELECT 1 FROM Users WHERE Email=@e AND PasswordHash=@p";
            var ok = Db.Scalar(sqlPw, new SqlParameter("@e", email), new SqlParameter("@p", hash));
            if (ok == null)
            {
                ViewBag.Error = "รหัสผ่านไม่ถูกต้อง";
                return View();
            }

            // set auth cookie (simple)
            var cookie = new HttpCookie("TBAuth");
            cookie["uid"] = row["UserId"].ToString();
            cookie["name"] = row["FullName"].ToString();
            cookie["role"] = row["Role"].ToString();
            cookie.Expires = DateTime.UtcNow.AddHours(12);
            cookie.HttpOnly = true;
            cookie.Secure = Request.IsSecureConnection;
            Response.Cookies.Add(cookie);
            return RedirectToAction("Index", "Home");
        }

        [HttpGet]
        public ActionResult Register() => View();

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Register(string FullName, string Email, string Phone, string LineId, string Password, string ConfirmPassword)
        {
            // basic validation
            if (string.IsNullOrWhiteSpace(FullName) || string.IsNullOrWhiteSpace(Email) || string.IsNullOrWhiteSpace(Password))
            {
                ViewBag.Error = "กรุณากรอกข้อมูลให้ครบถ้วน";
                return View();
            }
            if (!Email.Contains("@"))
            {
                ViewBag.Error = "อีเมลไม่ถูกต้อง";
                return View();
            }
            if (Password != ConfirmPassword)
            {
                ViewBag.Error = "ยืนยันรหัสผ่านไม่ตรงกัน";
                return View();
            }
            if (Password.Length < 6)
            {
                ViewBag.Error = "รหัสผ่านต้องยาวอย่างน้อย 6 ตัวอักษร";
                return View();
            }

            // duplicate?
            var dup = Db.Scalar("SELECT 1 FROM Users WHERE Email=@e AND IsDeleted=0",
                new SqlParameter("@e", Email));
            if (dup != null)
            {
                ViewBag.Error = "อีเมลนี้ถูกใช้สมัครแล้ว";
                return View();
            }

            var hash = Sha256(Password);
            var now = DateTime.UtcNow;

            var sql = @"
INSERT INTO Users(FullName, Email, Phone, LineId, PasswordHash, Role, Status, IsDeleted, CreatedAt)
VALUES(@n, @e, @p, @l, @h, @r, @s, 0, @now);
SELECT CAST(SCOPE_IDENTITY() AS int);";

            var newId = Db.Scalar(sql,
                new SqlParameter("@n", FullName ?? ""),
                new SqlParameter("@e", Email ?? ""),
                new SqlParameter("@p", Phone ?? ""),
                new SqlParameter("@l", LineId ?? ""),
                new SqlParameter("@h", hash),
                new SqlParameter("@r", "User"),
                new SqlParameter("@s", "ปกติ"),
                new SqlParameter("@now", now)
            );

            if (newId == null)
            {
                ViewBag.Error = "ไม่สามารถสร้างบัญชีได้";
                return View();
            }

            // auto-login
            var cookie = new HttpCookie("TBAuth");
            cookie["uid"] = Convert.ToString(newId);
            cookie["name"] = FullName ?? "";
            cookie["role"] = "User";
            cookie.Expires = DateTime.UtcNow.AddHours(12);
            cookie.HttpOnly = true;
            cookie.Secure = Request.IsSecureConnection;
            Response.Cookies.Add(cookie);

            TempData["ok"] = "สมัครสมาชิกสำเร็จ";
            SportsBook.Services.Notifier.Register(FullName, Email);
            return RedirectToAction("Index", "Home");
           

        }

        [HttpGet]
        public ActionResult Logout()
        {
            var cookie = new HttpCookie("TBAuth"); cookie.Expires = DateTime.UtcNow.AddDays(-1);
            cookie.HttpOnly = true;
            cookie.Secure = Request.IsSecureConnection;
            Response.Cookies.Add(cookie);
            return RedirectToAction("Login");
        }

        [HttpGet]
        public ActionResult Profile()
        {
            var uid = GetUserId();
            if (uid == null) return RedirectToAction("Login");
            string sql = "SELECT * FROM Users WHERE UserId=@id";
            var dt = Db.Query(sql, new SqlParameter("@id", uid));
            return View(dt.Rows[0]);
        }

        [HttpPost]
        public ActionResult Profile(string FullName, string Phone, string LineId)
        {
            var uid = GetUserId();
            if (uid == null) return RedirectToAction("Login");
            string sql = "UPDATE Users SET FullName=@n, Phone=@p, LineId=@l WHERE UserId=@id";
            Db.Execute(sql,
                new SqlParameter("@n", FullName ?? ""),
                new SqlParameter("@p", Phone ?? ""),
                new SqlParameter("@l", LineId ?? ""),
                new SqlParameter("@id", uid));
            ViewBag.Ok = true;
            string sql2 = "SELECT * FROM Users WHERE UserId=@id";
            var dt = Db.Query(sql2, new SqlParameter("@id", uid));
            return View(dt.Rows[0]);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult ChangePassword(string CurrentPassword, string NewPassword)
        {
            var uid = GetUserId();
            if (uid == null) return RedirectToAction("Login");
            var cur = Sha256(CurrentPassword ?? "");
            var ok = Db.Scalar("SELECT 1 FROM Users WHERE UserId=@id AND PasswordHash=@p",
                new SqlParameter("@id", uid),
                new SqlParameter("@p", cur));
            if (ok == null) { TempData["err"] = "รหัสผ่านเดิมไม่ถูกต้อง"; return RedirectToAction("Profile"); }
            var nw = Sha256(NewPassword ?? "");
            Db.Execute("UPDATE Users SET PasswordHash=@p WHERE UserId=@id",
                new SqlParameter("@p", nw), new SqlParameter("@id", uid));
            TempData["ok"] = "เปลี่ยนรหัสผ่านแล้ว";
            return RedirectToAction("Profile");
        }

        private byte[] Sha256(string s)
        {
            using (var sha = SHA256.Create())
                return sha.ComputeHash(Encoding.UTF8.GetBytes(s ?? ""));
        }

        private int? GetUserId()
        {
            var c = Request.Cookies["TBAuth"];
            if (c == null) return null;
            if (int.TryParse(c["uid"], out int id)) return id;
            return null;
        }
    }
}
