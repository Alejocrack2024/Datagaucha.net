/* Copyright (c) 2026 David-irusta
    This code is licensed under the MIT License (see LICENSE file for details) */

using Datagaucha.DAL.interfaces;
using Datagaucha.API.DTOs.Auth;
using Datagaucha.Domain.Auth;
using Datagaucha.Domain.Exceptions;
using Datagaucha.Domain.FileSystem;
using Datagaucha.Domain.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using System.Security.Claims;
using System.Net;
using System.Text.RegularExpressions;

namespace Datagaucha.API.Controllers.Auth;

[ApiController]
[Route("api/user")]
public class UserController : ControllerBase
{
    private readonly IUnitOfWork dataBase;
    private IWebHostEnvironment env;
    private JwtTokenGenerator generator;

    public UserController(
        IUnitOfWork database,
        IWebHostEnvironment env,
        JwtTokenGenerator generator)
    {
        this.dataBase = database;
        this.env = env;
        this.generator = generator;
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromForm] CreateUserRequest request)
    {
        await validationUser(request);

        Image? image = await generateImage(request);

        User user = createUser(request, image);

        await saveInDataBase(user);

        CreateUserResponse response = new CreateUserResponse
        {
            id = user.Id,
            name = user.Name,
            avatarUrl = user.GetAvatarurl(),
            userName = user.UserName
        };

        return Ok(new ResponseDTO<CreateUserResponse>
        {
            code = (int)HttpStatusCode.OK,
            message = "Usuario guardado correctamente",
            success = true,
            payload = response
        });
    }

    [HttpGet]
    public async Task<IActionResult> GetUsers(
        [FromQuery] PagedRequest request,
        [FromQuery] string search = "")
    {
        validationPaged(request.currentPage, request.pageSize);

        List<User> users = await this.dataBase.UserRepository.GetUsers(
            request.currentPage, request.pageSize, search);

        List<UserSummaryDTO> dtos = new List<UserSummaryDTO>();
        foreach (User u in users)
        {
            dtos.Add(new UserSummaryDTO
            {
                id = u.Id,
                userName = u.UserName,
                urlAvatar = u.GetAvatarurl()
            });
        }

        return Ok(new ResponseDTO<List<UserSummaryDTO>>
        {
            code = (int)HttpStatusCode.OK,
            message = "Usuarios obtenidos correctamente",
            success = true,
            payload = dtos
        });
    }

    [Authorize]
    [HttpGet("profile")]
    public async Task<IActionResult> GetProfile()
    {
        string? userIdClaim =
            User.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? User.FindFirst("sub")?.Value;

        if (!long.TryParse(userIdClaim, out long userId))
        {
            throw new InvalidCredentialsException(
                "No se pudo identificar al usuario autenticado."
            );
        }

        User? user = await dataBase.UserRepository.GetuserById(userId);

        if (user == null)
        {
            throw new BusinessNotFoundException("El usuario no existe.");
        }

        UserProfileResponse response = new UserProfileResponse
        {
            id = user.Id,
            name = user.Name,
            userName = user.UserName,
            dateBirth = user.DateBirth,
            avatarUrl = user.GetAvatarurl()
        };

        return Ok(new ResponseDTO<UserProfileResponse>
        {
            code = (int)HttpStatusCode.OK,
            message = "Perfil obtenido correctamente",
            success = true,
            payload = response
        });
    }

    [Authorize]
    [HttpGet("public-profile")]
    public async Task<IActionResult> GetPublicProfile([FromQuery] string userName)
    {
        User? user = await dataBase.UserRepository.GetuserByUserName(userName);
        if (user == null)
        {
            throw new BusinessNotFoundException("El usuario no existe.");
        }

        Ban? ban = await dataBase.BanRepository.GetBanByUserId(user.Id);
        if (ban != null && (ban.ExpiresAt == null || ban.ExpiresAt > DateTime.UtcNow))
        {
            throw new BusinessNotFoundException("El usuario no existe.");
        }

        PublicUserProfileResponse response = new PublicUserProfileResponse
        {
            id = user.Id,
            name = user.Name,
            userName = user.UserName,
            avatarUrl = user.GetAvatarurl()
        };

        return Ok(new ResponseDTO<PublicUserProfileResponse>
        {
            code = (int)HttpStatusCode.OK,
            message = "Perfil obtenido correctamente",
            success = true,
            payload = response
        });
    }

    [Authorize]
    [HttpPut("profile")]
    public async Task<IActionResult> UpdateProfile(
        [FromForm] UpdateProfileRequest request)
    {
        string? userIdClaim =
            User.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? User.FindFirst("sub")?.Value;

        if (!long.TryParse(userIdClaim, out long userId))
        {
            throw new InvalidCredentialsException(
                "No se pudo identificar al usuario autenticado."
            );
        }

        User? user = await dataBase.UserRepository.GetuserById(userId);

        if (user == null)
        {
            throw new BusinessNotFoundException("El usuario no existe.");
        }

        if (!string.IsNullOrWhiteSpace(request.password))
        {
            if (!PasswordValidator.IsValid(request.password))
            {
                throw new ValidationException(
                    "La contraseña debe tener entre 12 y 128 caracteres, " +
                    "una mayúscula, una minúscula, un número y un carácter especial."
                );
            }

            user.SetPassword(request.password);
        }

        if (string.IsNullOrWhiteSpace(request.name))
        {
            throw new ValidationException(
                "El nombre completo es un dato obligatorio."
            );
        }

        if (!Regex.IsMatch(request.name.Trim(), @"^[a-zA-ZáéíóúÁÉÍÓÚñÑüÜ\s]+$"))
        {
            throw new ValidationException(
                "El nombre de la persona solo puede contener letras y espacios"
            );
        }

        if (string.IsNullOrWhiteSpace(request.userName))
        {
            throw new ValidationException(
                "El nombre de usuario es un dato obligatorio."
            );
        }

        if (!Regex.IsMatch(request.userName.Trim(), @"^[a-zA-Z0-9_.-?]+$"))
        {
            throw new ValidationException(
                "El nombre de usuario solo puede contener letras, números, guion bajo, medio, signo de pregunta y punto, sin espacios"
            );
        }

        ValidationYears(request.dateBirth);

        string newUserName = request.userName.Trim();

        User? existingUser =
            await dataBase.UserRepository.GetuserByUserName(newUserName);

        if (existingUser != null && existingUser.Id != user.Id)
        {
            throw new ValidationException(
                "Ya existe un usuario con el nombre " + newUserName
            );
        }

        user.Name = request.name.Trim();
        user.UserName = newUserName;

        if (request.dateBirth.HasValue)
        {
            user.DateBirth = request.dateBirth.Value;
        }

        if (request.file != null && request.file.Length > 0)
        {
            FileStorageService storageService =
                new FileStorageService(env);

            Image newImage =
                await storageService.SaveImageAsync(request.file);

            user.Image = newImage;
        }

        await dataBase.SaveChangesAsync();

        UpdateProfileResponse response = new UpdateProfileResponse
        {
            id = user.Id,
            name = user.Name,
            userName = user.UserName,
            dateBirth = user.DateBirth,
            avatarUrl = user.GetAvatarurl()
        };

        return Ok(new ResponseDTO<UpdateProfileResponse>
        {
            code = (int)HttpStatusCode.OK,
            message = "Perfil actualizado correctamente",
            success = true,
            payload = response
        });
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest request)
    {
        User user = await validationLogin(request);

        string token = this.generator.GenerateToken(user.Id);

        LoginResponse response = new LoginResponse
        {
            id = user.Id,
            token = token,
            urlAvatar = user.GetAvatarurl(),
            userName = user.UserName
        };

        return Ok(new ResponseDTO<LoginResponse>
        {
            code = (int)HttpStatusCode.OK,
            message = "Login exitoso",
            success = true,
            payload = response
        });
    }

    private async Task saveInDataBase(User user)
    {
        await dataBase.UserRepository.Create(user);
        await this.dataBase.SaveChangesAsync();
    }

    private static User createUser(CreateUserRequest request, Image? image)
    {
        User user = new User
        {
            Name = request.name,
            UserName = request.userName,
            DateBirth = request.dateBirth,
            Image = image
        };

        user.SetPassword(request.password);

        return user;
    }

    private async Task<Image?> generateImage(CreateUserRequest request)
    {
        if (request.file is null) return null;

        FileStorageService fileStorageService = new FileStorageService(env);
        return await fileStorageService.SaveImageAsync(request.file);
    }

    private async Task validationUser(CreateUserRequest request)
    {
        ValidationYears(request.dateBirth);

        if (String.IsNullOrEmpty(request.name))
        {
            throw new ValidationException("El nombre de la persona es un dato obligatorio");
        }

        if (!Regex.IsMatch(request.name, @"^[a-zA-ZáéíóúÁÉÍÓÚñÑüÜ\s]+$"))
        {
            throw new ValidationException("El nombre de la persona solo puede contener letras y espacios");
        }

        if (!PasswordValidator.IsValid(request.password))
        {
            throw new ValidationException(
                "La contraseña debe tener entre 12 y 128 caracteres, " +
                "una mayúscula, una minúscula, un número y un carácter especial."
            );
        }

        if (String.IsNullOrEmpty(request.userName))
        {
            throw new ValidationException("El nombre de usuario es un dato obligatorio");
        }

        if (!Regex.IsMatch(request.userName, @"^[a-zA-Z0-9_.]+$"))
        {
            throw new ValidationException("El nombre de usuario solo puede contener letras, números, guion bajo y punto, sin espacios");
        }

        User? existedUser = await this.dataBase.UserRepository.GetuserByUserName(request.userName);

        if (existedUser != null)
        {
            throw new ValidationException("Ya existe un usuario con el nombre " + request.userName);
        }
    }

    private static void ValidationYears(DateTime? dateBirth)
    {
        if (dateBirth.HasValue)
        {
            if (dateBirth.Value.Date > DateTime.Today.AddYears(-18))
            {
                throw new ValidationException(
                    "Debes tener al menos 18 años."
                );
            }
            if (dateBirth.Value.Date < DateTime.Today.AddYears(-120))
            {
                throw new ValidationException(
                    "Edad maxima invalida."
                );
            }
        }
    }

    private static void validationPaged(int currentPage, int pageSize)
    {
        if (currentPage < 1)
        {
            throw new ValidationException("La pagina debe ser mayor o igual a 1");
        }

        if (pageSize < 1)
        {
            throw new ValidationException("El tamaño de pagina debe ser mayor o igual a 1");
        }
    }

    private async Task<User> validationLogin(LoginRequest request)
    {
        string userName = request.UserName ?? string.Empty;

        if (String.IsNullOrEmpty(userName))
        {
            throw new InvalidCredentialsException("Nombre de usuario es un dato obligatorio");
        }

        if (String.IsNullOrEmpty(request.Password))
        {
            throw new InvalidCredentialsException("La clave es un dato obligatorio");
        }

        if (!Regex.IsMatch(userName.Trim(), @"^[a-zA-Z0-9_.?-]+$"))
        {
            throw new ValidationException(
                "El nombre de usuario no puede contener espacios y solo losguientes caracteres: '?-_.'"
            );
        }

        User? user = await this.dataBase.UserRepository.GetuserByUserName(userName);
        if (user == null)
        {
            throw new InvalidCredentialsException("Nombre de usuario o contraseña incorrectos");
        }
        if (!user.IsPassword(request.Password))
        {
            throw new InvalidCredentialsException("Nombre de usuario o contraseña incorrectos");
        }

        await validationBan(user);

        return user;
    }

    private async Task validationBan(User user)
    {
        Ban? ban = await this.dataBase.BanRepository.GetBanByUserId(user.Id);

        if (ban != null)
        {
            throw new BusinessForbiddenException("Tu cuenta esta baneada: " + ban.Reason);
        }
    }
}